using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace NestOfNET
{
    internal sealed class TrayIcon : IDisposable
    {
        private readonly NotifyIcon _icon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _openItem;
        private readonly ToolStripMenuItem _repairItem;
        private readonly ToolStripMenuItem _exitItem;
        public bool Notifications { get; set; }

        public event Action OpenRequested;
        public event Action RepairRequested;
        public event Action ExitRequested;

        public TrayIcon(bool notifications)
        {
            Notifications = notifications;
            _menu = new ContextMenuStrip();
            _menu.RenderMode = ToolStripRenderMode.System;
            _openItem = new ToolStripMenuItem("Aç");
            _repairItem = new ToolStripMenuItem("Onar");
            _exitItem = new ToolStripMenuItem("Çıkış");
            _openItem.Click += delegate { if (OpenRequested != null) OpenRequested(); };
            _repairItem.Click += delegate { if (RepairRequested != null) RepairRequested(); };
            _exitItem.Click += delegate { if (ExitRequested != null) ExitRequested(); };
            _menu.Items.Add(_openItem);
            _menu.Items.Add(_repairItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_exitItem);

            _icon = new NotifyIcon();
            _icon.Icon = LoadIcon();
            _icon.Text = "NestOfNET";
            _icon.Visible = true;
            _icon.ContextMenuStrip = _menu;
            _icon.DoubleClick += delegate { if (OpenRequested != null) OpenRequested(); };
        }

        private static Icon LoadIcon()
        {
            try
            {
                using (Stream stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("NestOfNET.Assets.nest.ico"))
                {
                    if (stream != null) return new Icon(stream);
                }
            }
            catch { }
            return SystemIcons.Application;
        }

        private string _tooltip = "";

        public void SetState(string state, string tooltip)
        {
            try
            {
                string next = string.IsNullOrEmpty(tooltip) ? "NestOfNET" : tooltip.Length > 63 ? tooltip.Substring(0, 63) : tooltip;
                if (next == _tooltip) return;
                _tooltip = next;
                _icon.Text = next;
            }
            catch { }
        }

        public void Notify(string title, string text, bool warning)
        {
            if (!Notifications) return;
            try
            {
                _icon.BalloonTipTitle = title;
                _icon.BalloonTipText = text;
                _icon.BalloonTipIcon = warning ? ToolTipIcon.Warning : ToolTipIcon.Info;
                _icon.ShowBalloonTip(4000);
            }
            catch { }
        }

        public void RefreshLanguage()
        {
            try
            {
                _openItem.Text = L10n.T("Aç");
                _repairItem.Text = L10n.T("Onar");
                _exitItem.Text = L10n.T("Çıkış");
            }
            catch { }
        }

        public void Dispose()
        {
            try
            {
                _icon.Visible = false;
                _icon.Dispose();
                _menu.Dispose();
            }
            catch { }
        }
    }
}
