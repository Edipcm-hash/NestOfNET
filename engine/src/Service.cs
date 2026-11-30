using System;
using System.ServiceProcess;
using System.Threading;

namespace NestOfNET.Engine
{
    /// <summary>
    /// Windows service wrapper for the long-lived host. SCM owns recovery, so the old
    /// scheduled host task becomes a fallback instead of the primary control plane.
    /// </summary>
    internal sealed class NestService : ServiceBase
    {
        private Thread _thread;

        public NestService()
        {
            ServiceName = AppInfo.ServiceName;
            CanStop = true;
            CanShutdown = true;
            CanHandlePowerEvent = false;
            CanPauseAndContinue = false;
            AutoLog = true;
        }

        protected override void OnStart(string[] args)
        {
            try
            {
                Paths.EnsureDirectories();
                EngineSettings settings = EngineSettings.Load();
                if (settings.AutoConnect && settings.KillSwitch)
                {
                    string detail;
                    if (!LeakGuard.Arm(ScopeConfig.Load(), out detail))
                        Log.Warn("Servis kill switch: " + detail);
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Servis kill switch hatasi: " + ex.Message);
            }
            _thread = new Thread(delegate()
            {
                try
                {
                    Supervisor.Instance.RunHost(true);
                }
                catch (Exception ex)
                {
                    Log.Error("Servis host hatasi: " + ex);
                }
            });
            _thread.IsBackground = true;
            _thread.Name = "NestServiceHost";
            _thread.Start();
        }

        protected override void OnStop()
        {
            Supervisor.Instance.RequestShutdown();
            if (_thread != null)
            {
                try { _thread.Join(20000); } catch { }
            }
        }

        protected override void OnShutdown()
        {
            OnStop();
            base.OnShutdown();
        }
    }
}
