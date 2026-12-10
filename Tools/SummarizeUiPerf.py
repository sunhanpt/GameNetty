"""汇总一个微信开发包进程的营地 UI 性能日志。"""

import argparse
import re
import statistics
from collections import defaultdict
from pathlib import Path


def median(values, divisor=1):
    """把一组有效计数的中位数转换为指定单位，空集显示为缺失。"""
    valid = [value for value in values if value >= 0]
    return f"{statistics.median(valid) / divisor:.2f}" if valid else "--"


def summarize(lines):
    """按视图及成功打开序号汇总，内存采样保留原有的发生顺序。"""
    windows = defaultdict(dict)
    points = []
    for line in lines:
        if "[UiPerf]" not in line:
            continue
        fields = dict(re.findall(r"(\w+)=([\w-]+)", line.split("[UiPerf]", 1)[1]))
        if "view" in fields:
            samples = windows[fields["view"]]
            index = int(fields["open"])
            if index in samples:
                raise ValueError(f"{fields['view']} 的打开序号 {index} 重复，请使用单进程日志")
            samples[index] = [int(fields[key]) for key in ("totalUs", "bindUs", "bindGcBytes")]
        elif "point" in fields:
            points.append((fields["point"], int(fields["unityBytes"]), int(fields["managedBytes"])))
    if not windows and not points:
        raise ValueError("没有找到 [UiPerf] 采样")
    print("视图 / 阶段 / 样本数 / 总耗时中位数(ms) / 绑定中位数(ms) / 绑定分配中位数(KiB)")
    for view, samples in windows.items():
        for phase, group in (("首开", [samples[1]] if 1 in samples else []),
                             ("复开", [value for index, value in samples.items() if index > 1])):
            if group:
                total, bind, allocation = zip(*group)
                print(view, phase, len(group), median(total, 1000), median(bind, 1000), median(allocation, 1024), sep=" / ")
    for point, unity, managed in points:
        print(f"{point} / Unity {unity / 2**20:.2f} MiB / 托管堆 {managed / 2**20:.2f} MiB")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path, help="单个设备、单个进程的 UTF-8 文本日志")
    args = parser.parse_args()
    try:
        with args.log.open(encoding="utf-8-sig", errors="replace") as stream:
            summarize(stream)
    except (OSError, ValueError, KeyError) as error:
        parser.exit(1, f"{error}\n")
