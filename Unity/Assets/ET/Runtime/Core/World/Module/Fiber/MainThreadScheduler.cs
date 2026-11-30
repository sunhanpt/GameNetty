using System.Collections.Concurrent;
using System.Threading;

namespace ET
{
    internal class MainThreadScheduler: IScheduler
    {
        private readonly ConcurrentQueue<int> idQueue = new();
        private readonly ConcurrentQueue<int> addIds = new();
        private readonly FiberManager fiberManager;
        private readonly ThreadSynchronizationContext threadSynchronizationContext = new();

        public MainThreadScheduler(FiberManager fiberManager)
        {
            this.fiberManager = fiberManager;
        }

        public void Dispose()
        {
            this.addIds.Clear();
            this.idQueue.Clear();
        }

        public void Update()
        {
            this.Tick(lateUpdate: false);
        }

        public void LateUpdate()
        {
            this.Tick(lateUpdate: true);
        }

        private void Tick(bool lateUpdate)
        {
            // Unity must retain its synchronization context between scheduler callbacks.
            SynchronizationContext previousContext = SynchronizationContext.Current;
            Fiber previousFiber = Fiber.Instance;
            SynchronizationContext.SetSynchronizationContext(this.threadSynchronizationContext);
            try
            {
                if (!lateUpdate)
                {
                    this.threadSynchronizationContext.Update();
                }

                int count = this.idQueue.Count;
                while (count-- > 0 && this.idQueue.TryDequeue(out int id))
                {
                    Fiber fiber = this.fiberManager.Get(id);
                    if (fiber == null || fiber.IsDisposed)
                    {
                        continue;
                    }

                    Fiber.Instance = fiber;
                    SynchronizationContext.SetSynchronizationContext(fiber.ThreadSynchronizationContext);
                    if (lateUpdate)
                    {
                        fiber.LateUpdate();
                    }
                    else
                    {
                        fiber.Update();
                    }
                    Fiber.Instance = previousFiber;
                    this.idQueue.Enqueue(id);
                }

                if (lateUpdate)
                {
                    while (this.addIds.TryDequeue(out int id))
                    {
                        this.idQueue.Enqueue(id);
                    }
                }
            }
            finally
            {
                Fiber.Instance = previousFiber;
                SynchronizationContext.SetSynchronizationContext(previousContext);
            }
        }

        public void Add(int fiberId = 0)
        {
            this.addIds.Enqueue(fiberId);
        }
    }
}
