using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>为游戏设置窗口失焦后的运行行为。</summary>
public class RuninBackGround : MonoBehaviour
{
    /// <summary>启用窗口失焦后的后台运行。</summary>
    void Start()
    {
        Application.runInBackground = true;
    }
}
