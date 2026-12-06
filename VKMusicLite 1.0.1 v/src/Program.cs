using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace VKMusicLite
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [STAThread]
        private static void Main(string[] args)
        {
            bool created;
            using (Mutex mutex = new Mutex(true, "VKMusicLite_SingleInstance", out created))
            {
                if (!created)
                {
                    IntPtr existing = FindWindow(null, "VK Музыка");
                    if (existing != IntPtr.Zero)
                    {
                        ShowWindow(existing, 9 /* SW_RESTORE */);
                        SetForegroundWindow(existing);
                    }
                    return;
                }

                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                try
                {
                    // Обложки VK отдаются только по TLS 1.2+, а .NET по умолчанию может использовать старый протокол.
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                }
                catch
                {
                    // старая версия Windows/.NET — оставляем как есть
                }

                string startUrl = "https://vk.com/audio";
                if (args != null && args.Length > 0 && args[0].StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    startUrl = args[0];
                }

                Application.Run(new MainForm(startUrl));
            }
        }
    }

    internal sealed class AppSettings
    {
        public static readonly string BaseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VKMusicLite");

        private static readonly string IniPath = Path.Combine(BaseDir, "settings.ini");

        public int X = int.MinValue;
        public int Y = int.MinValue;
        public int Width = 560;
        public int Height = 860;
        public bool TopMost;
        public bool CloseToTray = true;
        public bool HintShown;
        public bool CleanMode = true;
        public int MiniX = int.MinValue;
        public int MiniY = int.MinValue;

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (!File.Exists(IniPath))
                {
                    return s;
                }

                foreach (string line in File.ReadAllLines(IniPath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();

                    switch (key)
                    {
                        case "X": s.X = ParseInt(val, s.X); break;
                        case "Y": s.Y = ParseInt(val, s.Y); break;
                        case "Width": s.Width = ParseInt(val, s.Width); break;
                        case "Height": s.Height = ParseInt(val, s.Height); break;
                        case "TopMost": s.TopMost = val == "1"; break;
                        case "CloseToTray": s.CloseToTray = val == "1"; break;
                        case "HintShown": s.HintShown = val == "1"; break;
                        case "CleanMode": s.CleanMode = val == "1"; break;
                        case "MiniX": s.MiniX = ParseInt(val, s.MiniX); break;
                        case "MiniY": s.MiniY = ParseInt(val, s.MiniY); break;
                    }
                }
            }
            catch
            {
                // повреждённый файл настроек — используем значения по умолчанию
            }

            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(BaseDir);
                string[] lines = new string[]
                {
                    "X=" + X,
                    "Y=" + Y,
                    "Width=" + Width,
                    "Height=" + Height,
                    "TopMost=" + (TopMost ? "1" : "0"),
                    "CloseToTray=" + (CloseToTray ? "1" : "0"),
                    "HintShown=" + (HintShown ? "1" : "0"),
                    "CleanMode=" + (CleanMode ? "1" : "0"),
                    "MiniX=" + MiniX,
                    "MiniY=" + MiniY
                };
                File.WriteAllLines(IniPath, lines);
            }
            catch
            {
                // не критично
            }
        }

        private static int ParseInt(string value, int fallback)
        {
            int result;
            return int.TryParse(value, out result) ? result : fallback;
        }
    }

    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "VKMusicLite";

        public static bool IsEnabled()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    object value = key.GetValue(ValueName);
                    string expected = "\"" + Application.ExecutablePath + "\"";
                    return value != null && string.Equals(value.ToString(), expected, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (key == null)
                {
                    return;
                }

                if (enabled)
                {
                    key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\"");
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
    }

    internal static class Ui
    {
        public static GraphicsPath RoundedRect(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Region RoundedRegion(Rectangle rect, int radius)
        {
            using (GraphicsPath path = RoundedRect(rect, radius))
            {
                return new Region(path);
            }
        }

        public static Image PlaceholderCover(int size)
        {
            Bitmap bitmap = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle rect = new Rectangle(0, 0, size, size);
                using (LinearGradientBrush brush = new LinearGradientBrush(
                    rect, Color.FromArgb(48, 48, 58), Color.FromArgb(26, 26, 32), 45f))
                {
                    g.FillRectangle(brush, rect);
                }

                using (Font font = new Font("Segoe UI Symbol", size * 0.42f, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(120, 120, 138)))
                using (StringFormat format = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center
                })
                {
                    g.DrawString("\u266B", font, brush, new RectangleF(0, 0, size, size), format);
                }
            }

            return bitmap;
        }
    }

    internal sealed class PlayerState
    {
        public bool Ok;
        public bool Has;
        public bool Playing;
        public bool Liked;
        public bool Shuffled;
        public bool Mix;
        public string Title = string.Empty;
        public string Artist = string.Empty;
        public string Art = string.Empty;
        public double Progress;
        public double Duration;

        public static PlayerState FromJson(string json)
        {
            PlayerState state = new PlayerState();
            if (string.IsNullOrEmpty(json) || json == "null")
            {
                return state;
            }

            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> data = serializer.Deserialize<Dictionary<string, object>>(json);
                if (data == null)
                {
                    return state;
                }

                state.Ok = GetBool(data, "ok");
                state.Has = GetBool(data, "has");
                state.Playing = GetBool(data, "playing");
                state.Liked = GetBool(data, "liked");
                state.Shuffled = GetBool(data, "shuffled");
                state.Mix = GetBool(data, "mix");
                state.Title = GetString(data, "title");
                state.Artist = GetString(data, "artist");
                state.Art = GetString(data, "art");
                state.Progress = GetDouble(data, "progress");
                state.Duration = GetDouble(data, "duration");
            }
            catch
            {
                // страница ещё не готова
            }

            return state;
        }

        private static bool GetBool(Dictionary<string, object> data, string key)
        {
            object value;
            if (!data.TryGetValue(key, out value) || value == null)
            {
                return false;
            }

            if (value is bool)
            {
                return (bool)value;
            }

            bool result;
            return bool.TryParse(value.ToString(), out result) && result;
        }

        private static string GetString(Dictionary<string, object> data, string key)
        {
            object value;
            if (!data.TryGetValue(key, out value) || value == null)
            {
                return string.Empty;
            }

            return value.ToString();
        }

        private static double GetDouble(Dictionary<string, object> data, string key)
        {
            object value;
            if (!data.TryGetValue(key, out value) || value == null)
            {
                return 0;
            }

            if (value is double)
            {
                return (double)value;
            }

            if (value is int)
            {
                return (int)value;
            }

            double result;
            return double.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out result)
                ? result
                : 0;
        }
    }

    internal sealed class MainForm : Form
    {
        private const int HotkeyId = 0xB001;
        private const int MiniHotkeyId = 0xB002;
        private const uint ModAlt = 0x0001;
        private const uint ModControl = 0x0002;
        private const int WmHotkey = 0x0312;

        private const string HelperScript = @"
(function(){
  if (window.__vkmLite) { try { window.__vkmLite.applyClean(); } catch(e){} return 'already'; }
  var L = {};
  window.__vkmLite = L;
  L.clean = true;
  try { if (localStorage.getItem('vkmLiteClean') === '0') L.clean = false; } catch(e){}
  window.__vkmLiteClean = L.clean;

  L.req = function(){
    if (window.__vkmLiteReq) return window.__vkmLiteReq;
    try {
      window.webpackChunkvkweb.push([[Math.floor(Math.random()*1e9)], {}, function(req){ window.__vkmLiteReq = req; }]);
    } catch(e) {}
    return window.__vkmLiteReq || null;
  };

  L.player = function(){
    try { return window.getAudioPlayer ? window.getAudioPlayer() : null; } catch(e){ return null; }
  };

  L.audio = function(){
    var p = L.player();
    if (!p) return null;
    try { return p.getCurrentAudioData ? p.getCurrentAudioData() : null; } catch(e){ return null; }
  };

  L.owned = function(d){
    if (!d) return false;
    try {
      var req = L.req();
      if (!req) return false;
      var svc = req(534171).ensureAudioPageMusicService();
      var Id = req(907939).MusicAudioIdentity;
      var id = new Id({id:d.id, ownerId:d.ownerId, accessKey:d.accessKey});
      return svc.audioOwning.getHasOwnedState(id) === true;
    } catch(e){ return false; }
  };

  L.state = function(){
    var p = L.player();
    if (!p) return {ok:false, has:false, playing:false, liked:false};
    var d = L.audio();
    if (!d) return {ok:true, has:false, playing:false, liked:false};
    var playing = false;
    try { playing = p.isPlaying(); } catch(e){}
    var prog = 0;
    try { prog = p.getCurrentProgress(); } catch(e){}
    var art = '';
    if (d.artwork && d.artwork.length) {
      var a = d.artwork[0];
      art = (typeof a === 'string') ? a : ((a && a.src) || '');
    }
    if (!art) {
      try {
        var ms = navigator.mediaSession;
        var md = ms && ms.metadata;
        if (md && md.artwork && md.artwork.length) art = md.artwork[md.artwork.length-1].src;
      } catch(e){}
    }
    var shuffled = false;
    try { var queue = p.getPlaylistQueue ? p.getPlaylistQueue() : null; shuffled = !!(queue && queue.shuffled); } catch(e){}
    var mix = false;
    try { mix = (typeof p._playingContext === 'string' && p._playingContext.indexOf('vkmix') >= 0); } catch(e){}
    return {
      ok:true,
      has:true,
      title: d.title || '',
      artist: (d.author && d.author.raw) || '',
      art: art || '',
      playing: playing,
      liked: L.owned(d),
      shuffled: shuffled,
      mix: mix,
      progress: prog || 0,
      duration: d.duration || 0
    };
  };

  L.mixCardButton = function(){
    var spans = document.querySelectorAll('span');
    for (var i = 0; i < spans.length; i++) {
      var label = (spans[i].innerText || '').replace(/\s+/g, ' ').trim();
      if (label !== 'Слушать VK Микс') continue;
      var node = spans[i];
      for (var depth = 0; depth < 8 && node; depth++) {
        var buttons = node.querySelectorAll ? node.querySelectorAll('button') : null;
        if (buttons) {
          for (var b = 0; b < buttons.length; b++) {
            var r = buttons[b].getBoundingClientRect();
            if (r.width >= 36 && r.width <= 80 && r.height >= 36 && r.height <= 80) return buttons[b];
          }
        }
        if (node.tagName === 'SECTION') break;
        node = node.parentElement;
      }
      var sec = spans[i].closest ? spans[i].closest('section') : null;
      if (!sec) continue;
      var all = sec.querySelectorAll('button');
      for (var k = 0; k < all.length; k++) {
        var text = (all[k].innerText || '').replace(/\s+/g, ' ').trim();
        if (text === 'Слушать' || text === 'Пауза') return all[k];
      }
    }
    return null;
  };

  L.openHomeAndStartMix = function(){
    var links = document.querySelectorAll('a[role=tab],a');
    for (var i = 0; i < links.length; i++) {
      var href = links[i].getAttribute('href') || '';
      var text = (links[i].innerText || '').replace(/\s+/g, ' ').trim();
      if (href.indexOf('section=general') >= 0 || text === 'Главная') {
        links[i].click();
        setTimeout(function(){
          try {
            var b = L.mixCardButton();
            if (b) b.click();
          } catch(e){}
        }, 900);
        return true;
      }
    }
    return false;
  };

  L.cmd = function(action){
    var p = L.player();
    if (!p) return false;
    try {
      if (action === 'prev') { p.playPrevByButton(); return true; }
      if (action === 'next') { p.playNextByButton(); return true; }
      if (action === 'toggle') {
        if (p.isPlaying()) p.pauseByButton();
        else if (p.play) p.play();
        else p.resume();
        return true;
      }
      if (action === 'shuffle') {
        p.toggleShuffle();
        return true;
      }
      if (action === 'mix') {
        var playlist = null;
        try { playlist = p.getCurrentPlaylist ? p.getCurrentPlaylist() : null; } catch(e){}
        var onMix = false;
        try { onMix = !!(playlist && playlist.getType && playlist.getType() === 'vkmix'); } catch(e){}
        if (onMix) {
          try { if (!p.isPlaying()) { if (p.play) p.play(); else p.resume(); } } catch(e){}
          return true;
        }
        var mixButton = L.mixCardButton();
        if (mixButton) { mixButton.click(); return true; }
        return L.openHomeAndStartMix();
      }
      if (action === 'like') {
        var d = L.audio();
        if (!d) return false;
        var req = L.req();
        if (!req) return false;
        req(472452).toggleAddAudio(null, d);
        return true;
      }
    } catch(e) { return false; }
    return false;
  };

  L.applyClean = function(){
    var on = (typeof L.clean === 'boolean') ? L.clean : !!window.__vkmLiteClean;
    var isMusic = /^\/(audio|music)/.test(location.pathname);
    var id = 'vkm-lite-style';
    var el = document.getElementById(id);
    if (!on || !isMusic) {
      if (el && el.parentNode) el.parentNode.removeChild(el);
      return false;
    }
    if (!el) {
      el = document.createElement('style');
      el.id = id;
      (document.head || document.documentElement).appendChild(el);
    }
    el.textContent = [
      '#page_header_cont,#layout_sidebar,#ads_wrapper,#ads_with_extra,#ads_leftmenu,#l_ads,#l_ad,#l_invite_menu_promo,.trg-b-banner-block,.FCPanel,[id^=ads_],[id^=trg-b-],[class*=LeftAds]{display:none !important;}',
      '#page_layout{margin-left:0 !important;padding-left:0 !important;padding-right:0 !important;width:100% !important;max-width:none !important;}',
      '#spa_layout_content > div[style*=""position: fixed""]{top:0 !important;background:#222222 !important;}',
      '#page_layout > div[class*=LayoutWrapper__body]{padding-top:0 !important;}',
      '#page_body,#spa_layout_content{width:100% !important;max-width:none !important;}',
      '#layout_wrapper_root,#page_wrap,.vkui__root{max-width:none !important;}',
      'html,body{background:#0f0f10 !important;overflow-x:hidden !important;}',
      '#page_wrap{overflow-x:hidden !important;}'
    ].join(' ');
    return true;
  };

  L.setClean = function(on){
    L.clean = !!on;
    window.__vkmLiteClean = L.clean;
    try { localStorage.setItem('vkmLiteClean', L.clean ? '1' : '0'); } catch(e){}
    return L.applyClean();
  };

  try { L.req(); } catch(e){}
  L.applyClean();
  setInterval(function(){ try { L.applyClean(); } catch(e){} }, 1000);
  return 'ok';
})()
";

        private readonly AppSettings settings;
        private readonly string startUrl;
        private WebView2 web;
        private NotifyIcon tray;
        private ToolStripMenuItem topMostItem;
        private ToolStripMenuItem autostartItem;
        private ToolStripMenuItem miniItem;
        private ToolStripMenuItem cleanItem;
        private MiniPlayerForm mini;
        private Icon appIcon;
        private bool exiting;
        private bool helperReady;
        private bool cleanMode;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        public MainForm(string startUrl)
        {
            this.startUrl = startUrl;
            settings = AppSettings.Load();
            cleanMode = settings.CleanMode;

            Text = "VK Музыка";
            BackColor = Color.FromArgb(20, 20, 22);
            MinimumSize = new Size(360, 520);
            ShowIcon = true;
            KeyPreview = true;
            TopMost = settings.TopMost;

            try
            {
                appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                appIcon = null;
            }

            if (appIcon == null)
            {
                appIcon = BuildFallbackIcon();
            }

            Icon = appIcon;

            web = new WebView2();
            web.Dock = DockStyle.Fill;
            web.DefaultBackgroundColor = Color.FromArgb(20, 20, 22);
            Controls.Add(web);

            ApplySavedBounds();
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            SetupTray();
            RegisterGlobalHotkeys();

            try
            {
                await InitWebViewAsync();
            }
            catch (Exception ex)
            {
                ShowStartupError(ex);
            }
        }

        private async Task InitWebViewAsync()
        {
            string dataFolder = Path.Combine(AppSettings.BaseDir, "WebView2");
            Directory.CreateDirectory(dataFolder);

            string browserArgs = "--autoplay-policy=no-user-gesture-required";
            if (Environment.GetEnvironmentVariable("VKMUSIC_DEBUG") == "1")
            {
                browserArgs += " --remote-debugging-port=9223";
            }

            CoreWebView2EnvironmentOptions options =
                new CoreWebView2EnvironmentOptions(browserArgs, null, null, false, null);

            CoreWebView2Environment environment =
                await CoreWebView2Environment.CreateAsync(null, dataFolder, options);

            await web.EnsureCoreWebView2Async(environment);

            CoreWebView2 core = web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = true;
            core.Settings.AreBrowserAcceleratorKeysEnabled = true;

            core.NewWindowRequested += Core_NewWindowRequested;
            core.NavigationCompleted += Core_NavigationCompleted;

            try
            {
                // Скрипт запускается до отрисовки каждой новой страницы,
                // поэтому чистый режим не «мигает» при переходах внутри VK.
                await core.AddScriptToExecuteOnDocumentCreatedAsync(HelperScript);
            }
            catch
            {
                // запасной вариант — внедрение после загрузки страницы
            }

            core.Navigate(startUrl);
            web.Focus();
        }

        private void Core_NewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;

            Uri uri;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out uri))
            {
                return;
            }

            bool isVk = uri.Host.EndsWith("vk.com", StringComparison.OrdinalIgnoreCase)
                        || uri.Host.EndsWith("vk.ru", StringComparison.OrdinalIgnoreCase)
                        || uri.Host.EndsWith("vk.me", StringComparison.OrdinalIgnoreCase);

            bool isAwayLink = uri.AbsolutePath.IndexOf("away", StringComparison.OrdinalIgnoreCase) >= 0;

            if (isVk && !isAwayLink)
            {
                web.CoreWebView2.Navigate(e.Uri);
            }
            else
            {
                OpenInBrowser(e.Uri);
            }
        }

        private async void Core_NavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            helperReady = false;
            if (e.IsSuccess)
            {
                await EnsureHelperAsync();
                web.Focus();
            }
        }

        private static void OpenInBrowser(string url)
        {
            try
            {
                System.Diagnostics.Process.Start(url);
            }
            catch
            {
                // ignore
            }
        }

        private async Task EnsureHelperAsync()
        {
            if (helperReady)
            {
                return;
            }

            if (web == null || web.CoreWebView2 == null)
            {
                return;
            }

            try
            {
                await web.CoreWebView2.ExecuteScriptAsync(HelperScript);
                await web.CoreWebView2.ExecuteScriptAsync(
                    "window.__vkmLite ? window.__vkmLite.setClean(" + (cleanMode ? "true" : "false") + ") : false");
                helperReady = true;
            }
            catch
            {
                // страница перезагружается — попробуем при следующем обращении
            }
        }

        internal async Task<string> RunScriptAsync(string script)
        {
            try
            {
                if (web == null || web.CoreWebView2 == null)
                {
                    return null;
                }

                return await web.CoreWebView2.ExecuteScriptAsync(script);
            }
            catch
            {
                return null;
            }
        }

        internal async Task<PlayerState> GetPlayerStateAsync()
        {
            await EnsureHelperAsync();
            string json = await RunScriptAsync("window.__vkmLite ? window.__vkmLite.state() : null");
            return PlayerState.FromJson(json);
        }

        internal async Task<bool> SendPlayerCommandAsync(string action)
        {
            await EnsureHelperAsync();
            string result = await RunScriptAsync(
                "window.__vkmLite ? window.__vkmLite.cmd('" + action + "') : false");
            return result != null && result.IndexOf("true", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private async Task SetCleanModeAsync(bool on)
        {
            cleanMode = on;
            settings.CleanMode = on;
            settings.Save();

            if (cleanItem != null && cleanItem.Checked != on)
            {
                cleanItem.Checked = on;
            }

            await EnsureHelperAsync();
            await RunScriptAsync(
                "window.__vkmLite ? window.__vkmLite.setClean(" + (on ? "true" : "false") + ") : false");
        }

        private void SetupTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip();

            ToolStripMenuItem toggleItem = new ToolStripMenuItem("Открыть / свернуть");
            toggleItem.Font = new Font(toggleItem.Font, FontStyle.Bold);
            toggleItem.Click += delegate { ToggleVisible(); };

            miniItem = new ToolStripMenuItem("Мини-плеер");
            miniItem.CheckOnClick = false;
            miniItem.Click += delegate { ToggleMiniPlayer(); };

            cleanItem = new ToolStripMenuItem("Чистый режим (только музыка)");
            cleanItem.CheckOnClick = true;
            cleanItem.Checked = cleanMode;
            cleanItem.CheckedChanged += async delegate { await SetCleanModeAsync(cleanItem.Checked); };

            topMostItem = new ToolStripMenuItem("Поверх всех окон");
            topMostItem.CheckOnClick = true;
            topMostItem.Checked = TopMost;
            topMostItem.CheckedChanged += delegate
            {
                TopMost = topMostItem.Checked;
                settings.TopMost = topMostItem.Checked;
                settings.Save();
            };

            autostartItem = new ToolStripMenuItem("Запускать с Windows");
            autostartItem.CheckOnClick = true;
            autostartItem.Checked = Autostart.IsEnabled();
            autostartItem.CheckedChanged += delegate
            {
                try
                {
                    Autostart.SetEnabled(autostartItem.Checked);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Не удалось изменить автозапуск:\n" + ex.Message,
                        "VK Музыка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            ToolStripMenuItem reloadItem = new ToolStripMenuItem("Перезагрузить страницу");
            reloadItem.Click += delegate
            {
                if (web.CoreWebView2 != null)
                {
                    web.CoreWebView2.Reload();
                }
            };

            ToolStripMenuItem browserItem = new ToolStripMenuItem("Открыть в браузере");
            browserItem.Click += delegate { OpenInBrowser("https://vk.com/audio"); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Выход");
            exitItem.Click += delegate { ExitApp(); };

            menu.Items.Add(toggleItem);
            menu.Items.Add(miniItem);
            menu.Items.Add(cleanItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(topMostItem);
            menu.Items.Add(autostartItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(reloadItem);
            menu.Items.Add(browserItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            tray = new NotifyIcon();
            tray.Icon = appIcon;
            tray.Text = "VK Музыка";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += delegate { ToggleVisible(); };
        }

        private void RegisterGlobalHotkeys()
        {
            try
            {
                RegisterHotKey(Handle, HotkeyId, ModControl | ModAlt, 0x4D /* M */);
            }
            catch
            {
                // горячая клавиша не критична
            }

            try
            {
                RegisterHotKey(Handle, MiniHotkeyId, ModControl | ModAlt, 0x50 /* P */);
            }
            catch
            {
                // горячая клавиша не критична
            }
        }

        internal void ToggleMiniPlayer()
        {
            if (mini != null && !mini.IsDisposed && mini.Visible)
            {
                mini.HideMini();
                return;
            }

            ShowMiniPlayer();
        }

        internal void ShowMiniPlayer()
        {
            if (mini == null || mini.IsDisposed)
            {
                mini = new MiniPlayerForm(this);
            }

            mini.Show();
            mini.BringToFront();
            mini.StartPolling();
        }

        internal void OnMiniVisibilityChanged(bool visible)
        {
            if (miniItem != null)
            {
                miniItem.Checked = visible;
            }
        }

        internal Point GetMiniLocation(Size size)
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Point point;

            if (settings.MiniX == int.MinValue || settings.MiniY == int.MinValue)
            {
                point = new Point(area.Right - size.Width - 24, area.Bottom - size.Height - 24);
            }
            else
            {
                point = new Point(settings.MiniX, settings.MiniY);
            }

            Screen screen = Screen.FromPoint(point);
            Rectangle work = screen.WorkingArea;
            int x = Math.Max(work.Left, Math.Min(point.X, work.Right - size.Width));
            int y = Math.Max(work.Top, Math.Min(point.Y, work.Bottom - size.Height));
            return new Point(x, y);
        }

        internal void SaveMiniBounds(int x, int y)
        {
            settings.MiniX = x;
            settings.MiniY = y;
            settings.Save();
        }

        internal void ShowMainWindow()
        {
            ShowFromTray();
        }

        internal void ExitApp()
        {
            exiting = true;
            Close();
        }

        private void ToggleVisible()
        {
            if (Visible && WindowState != FormWindowState.Minimized)
            {
                HideToTray();
            }
            else
            {
                ShowFromTray();
            }
        }

        private void HideToTray()
        {
            Hide();

            if (!settings.HintShown && tray != null)
            {
                tray.ShowBalloonTip(2500, "VK Музыка",
                    "Приложение свёрнуто в трей. Двойной клик по иконке — открыть.",
                    ToolTipIcon.Info);
                settings.HintShown = true;
            }

            SaveBounds();
            settings.Save();
        }

        private void ShowFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            if (web != null)
            {
                web.Focus();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            if (WindowState == FormWindowState.Minimized && settings.CloseToTray && !exiting && Visible)
            {
                BeginInvoke(new Action(HideToTray));
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing && settings.CloseToTray)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }

            SaveBounds();
            settings.Save();

            try
            {
                UnregisterHotKey(Handle, HotkeyId);
                UnregisterHotKey(Handle, MiniHotkeyId);
            }
            catch
            {
                // ignore
            }

            if (mini != null)
            {
                mini.CloseForExit();
                mini.Dispose();
                mini = null;
            }

            if (tray != null)
            {
                tray.Visible = false;
                tray.Dispose();
                tray = null;
            }

            base.OnFormClosing(e);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            TryEnableDarkTitleBar();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotkey)
            {
                int id = m.WParam.ToInt32();
                if (id == HotkeyId)
                {
                    ToggleVisible();
                    return;
                }

                if (id == MiniHotkeyId)
                {
                    ToggleMiniPlayer();
                    return;
                }
            }

            base.WndProc(ref m);
        }

        private void TryEnableDarkTitleBar()
        {
            try
            {
                int enabled = 1;
                if (DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(Handle, 19, ref enabled, sizeof(int));
                }
            }
            catch
            {
                // старая версия Windows — просто светлый заголовок
            }
        }

        private void ApplySavedBounds()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int defaultWidth = Math.Min(settings.Width, area.Width - 40);
            int defaultHeight = Math.Min(settings.Height, area.Height - 40);
            defaultWidth = Math.Max(360, defaultWidth);
            defaultHeight = Math.Max(520, defaultHeight);

            if (settings.X == int.MinValue || settings.Y == int.MinValue)
            {
                StartPosition = FormStartPosition.CenterScreen;
                Size = new Size(defaultWidth, defaultHeight);
                return;
            }

            Rectangle saved = new Rectangle(
                settings.X,
                settings.Y,
                Math.Max(360, settings.Width),
                Math.Max(520, settings.Height));

            Screen target = null;
            int bestVisibleArea = 0;

            foreach (Screen screen in Screen.AllScreens)
            {
                Rectangle intersection = Rectangle.Intersect(screen.WorkingArea, saved);
                int visibleArea = intersection.Width * intersection.Height;
                if (visibleArea > bestVisibleArea)
                {
                    bestVisibleArea = visibleArea;
                    target = screen;
                }
            }

            if (target == null || bestVisibleArea < 5000)
            {
                StartPosition = FormStartPosition.CenterScreen;
                Size = new Size(defaultWidth, defaultHeight);
                return;
            }

            Rectangle work = target.WorkingArea;
            int width = Math.Min(saved.Width, work.Width);
            int height = Math.Min(saved.Height, work.Height);

            // Держим окно целиком в пределах экрана, чтобы оно не «улетало» за край.
            int x = Math.Max(work.Left, Math.Min(saved.X, work.Right - width));
            int y = Math.Max(work.Top, Math.Min(saved.Y, work.Bottom - height));

            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(x, y, width, height);
        }

        private void SaveBounds()
        {
            Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }

            settings.X = bounds.X;
            settings.Y = bounds.Y;
            settings.Width = bounds.Width;
            settings.Height = bounds.Height;
        }

        private void ShowStartupError(Exception ex)
        {
            string message = "Не удалось запустить движок WebView2.\n\n" + ex.Message +
                "\n\nСкорее всего, не установлен компонент «Microsoft Edge WebView2 Runtime»." +
                "\nОткрыть страницу загрузки?";
            DialogResult result = MessageBox.Show(this, message, "VK Музыка",
                MessageBoxButtons.YesNo, MessageBoxIcon.Error);

            if (result == DialogResult.Yes)
            {
                OpenInBrowser("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
            }
        }

        private static Icon BuildFallbackIcon()
        {
            using (Bitmap bitmap = new Bitmap(64, 64))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);

                    Rectangle rect = new Rectangle(2, 2, 60, 60);
                    using (GraphicsPath path = Ui.RoundedRect(rect, 14))
                    using (LinearGradientBrush brush = new LinearGradientBrush(
                        rect, Color.FromArgb(0, 119, 255), Color.FromArgb(0, 82, 204), 45f))
                    {
                        g.FillPath(brush, path);
                    }

                    using (Pen pen = new Pen(Color.White, 5f))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, 27, 44, 27, 18);
                        g.DrawLine(pen, 27, 18, 44, 22);
                        g.DrawLine(pen, 44, 22, 44, 36);
                    }

                    using (SolidBrush brush = new SolidBrush(Color.White))
                    {
                        g.FillEllipse(brush, 16, 38, 18, 14);
                        g.FillEllipse(brush, 33, 30, 18, 14);
                    }
                }

                IntPtr handle = bitmap.GetHicon();
                try
                {
                    using (Icon temporary = Icon.FromHandle(handle))
                    {
                        return (Icon)temporary.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(handle);
                }
            }
        }
    }

    internal enum MiniGlyph
    {
        Previous,
        Play,
        Pause,
        Next,
        Shuffle,
        Mix,
        HeartEmpty,
        HeartFull,
        Close
    }

    internal sealed class MiniButton : Control
    {
        private bool hover;
        private bool pressed;
        private MiniGlyph glyph = MiniGlyph.Play;
        private bool active;

        public MiniButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint
                     | ControlStyles.UserPaint
                     | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.SupportsTransparentBackColor
                     | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        public MiniGlyph Glyph
        {
            get { return glyph; }
            set
            {
                if (glyph != value)
                {
                    glyph = value;
                    Invalidate();
                }
            }
        }

        public bool Active
        {
            get { return active; }
            set
            {
                if (active != value)
                {
                    active = value;
                    Invalidate();
                }
            }
        }

        public bool Large { get; set; }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false;
            pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                pressed = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color circle;
            Color icon;

            if (active)
            {
                circle = glyph == MiniGlyph.HeartFull
                    ? Color.FromArgb(255, 77, 109)
                    : Color.FromArgb(0, 119, 255);
                icon = Color.White;
            }
            else
            {
                circle = pressed
                    ? Color.FromArgb(224, 232, 234, 240)
                    : (hover ? Color.White : Color.FromArgb(238, 250, 251, 255));
                icon = Color.FromArgb(24, 24, 30);
            }

            if (Large && !active)
            {
                circle = pressed ? Color.FromArgb(232, 236, 238, 244) : Color.White;
                icon = Color.FromArgb(0, 96, 208);
            }

            using (SolidBrush brush = new SolidBrush(circle))
            {
                g.FillEllipse(brush, new Rectangle(0, 0, Width - 1, Height - 1));
            }

            float s = Math.Min(Width, Height);
            float cx = Width / 2f;
            float cy = Height / 2f;
            DrawGlyph(g, icon, cx, cy, s);
        }

        private void DrawGlyph(Graphics g, Color color, float cx, float cy, float s)
        {
            switch (glyph)
            {
                case MiniGlyph.Previous:
                    DrawSkip(g, color, cx, cy, s, true);
                    break;
                case MiniGlyph.Next:
                    DrawSkip(g, color, cx, cy, s, false);
                    break;
                case MiniGlyph.Play:
                    DrawPlay(g, color, cx, cy, s);
                    break;
                case MiniGlyph.Pause:
                    DrawPause(g, color, cx, cy, s);
                    break;
                case MiniGlyph.Shuffle:
                    DrawShuffle(g, color, cx, cy, s);
                    break;
                case MiniGlyph.Mix:
                    DrawMix(g, color, cx, cy, s);
                    break;
                case MiniGlyph.HeartEmpty:
                case MiniGlyph.HeartFull:
                    DrawHeart(g, color, s, glyph == MiniGlyph.HeartFull);
                    break;
                case MiniGlyph.Close:
                    DrawClose(g, color, cx, cy, s);
                    break;
            }
        }

        private static void DrawSkip(Graphics g, Color color, float cx, float cy, float s, bool previous)
        {
            float triHeight = s * 0.44f;
            float triWidth = s * 0.28f;
            float barWidth = s * 0.10f;
            float gap = s * 0.035f;
            float total = barWidth + gap + triWidth;
            float left = cx - total / 2f;

            using (SolidBrush brush = new SolidBrush(color))
            {
                if (previous)
                {
                    g.FillRectangle(brush, left, cy - triHeight / 2f, barWidth, triHeight);
                    PointF[] triangle =
                    {
                        new PointF(left + barWidth + gap, cy),
                        new PointF(left + barWidth + gap + triWidth, cy - triHeight / 2f),
                        new PointF(left + barWidth + gap + triWidth, cy + triHeight / 2f)
                    };
                    g.FillPolygon(brush, triangle);
                }
                else
                {
                    PointF[] triangle =
                    {
                        new PointF(left, cy - triHeight / 2f),
                        new PointF(left + triWidth, cy),
                        new PointF(left, cy + triHeight / 2f)
                    };
                    g.FillPolygon(brush, triangle);
                    g.FillRectangle(brush, left + triWidth + gap, cy - triHeight / 2f, barWidth, triHeight);
                }
            }
        }

        private static void DrawPlay(Graphics g, Color color, float cx, float cy, float s)
        {
            float height = s * 0.48f;
            float width = s * 0.38f;
            PointF[] triangle =
            {
                new PointF(cx - width * 0.42f + 1f, cy - height / 2f),
                new PointF(cx + width * 0.58f + 1f, cy),
                new PointF(cx - width * 0.42f + 1f, cy + height / 2f)
            };

            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPolygon(brush, triangle);
            }
        }

        private static void DrawPause(Graphics g, Color color, float cx, float cy, float s)
        {
            float barWidth = s * 0.11f;
            float barHeight = s * 0.44f;
            float gap = s * 0.11f;
            float total = barWidth * 2 + gap;
            float left = cx - total / 2f;

            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillRectangle(brush, left, cy - barHeight / 2f, barWidth, barHeight);
                g.FillRectangle(brush, left + barWidth + gap, cy - barHeight / 2f, barWidth, barHeight);
            }
        }

        private static void DrawShuffle(Graphics g, Color color, float cx, float cy, float s)
        {
            float reach = s * 0.29f;
            float height = s * 0.17f;
            float arrow = s * 0.10f;

            using (Pen pen = new Pen(color, Math.Max(2f, s * 0.070f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawBezier(pen, cx - reach, cy + height, cx - reach * 0.25f, cy + height,
                    cx + reach * 0.25f, cy - height, cx + reach - arrow, cy - height);
                g.DrawBezier(pen, cx - reach, cy - height, cx - reach * 0.25f, cy - height,
                    cx + reach * 0.25f, cy + height, cx + reach - arrow, cy + height);
            }

            using (SolidBrush brush = new SolidBrush(color))
            {
                PointF[] upper =
                {
                    new PointF(cx + reach, cy - height),
                    new PointF(cx + reach - arrow, cy - height - arrow * 0.82f),
                    new PointF(cx + reach - arrow, cy - height + arrow * 0.82f)
                };
                PointF[] lower =
                {
                    new PointF(cx + reach, cy + height),
                    new PointF(cx + reach - arrow, cy + height - arrow * 0.82f),
                    new PointF(cx + reach - arrow, cy + height + arrow * 0.82f)
                };
                g.FillPolygon(brush, upper);
                g.FillPolygon(brush, lower);
            }
        }

        private static void DrawMix(Graphics g, Color color, float cx, float cy, float s)
        {
            float barWidth = s * 0.095f;
            float gap = s * 0.050f;
            float[] heights = { s * 0.20f, s * 0.40f, s * 0.31f, s * 0.17f };
            float total = barWidth * heights.Length + gap * (heights.Length - 1);
            float left = cx - total / 2f;
            float bottom = cy + s * 0.19f;

            using (SolidBrush brush = new SolidBrush(color))
            {
                for (int i = 0; i < heights.Length; i++)
                {
                    g.FillRectangle(brush, left + i * (barWidth + gap), bottom - heights[i], barWidth, heights[i]);
                }
            }
        }

        private static void DrawHeart(Graphics g, Color color, float s, bool filled)
        {
            using (Font font = new Font("Segoe UI Symbol", s * 0.52f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                TextRenderer.DrawText(g, filled ? "\u2665" : "\u2661", font,
                    new Rectangle(0, 0, (int)(s + 0.5f), (int)(s + 0.5f) + 1), color,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            }
        }

        private static void DrawClose(Graphics g, Color color, float cx, float cy, float s)
        {
            float radius = s * 0.16f;
            using (Pen pen = new Pen(color, Math.Max(2f, s * 0.11f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, cx - radius, cy - radius, cx + radius, cy + radius);
                g.DrawLine(pen, cx - radius, cy + radius, cx + radius, cy - radius);
            }
        }
    }

    internal sealed class MiniPlayerForm : Form
    {
        private const int WmNcLButtonDown = 0xA1;
        private const int HtCaption = 0x2;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private readonly MainForm main;
        private readonly System.Windows.Forms.Timer timer;
        private readonly System.Windows.Forms.Timer saveTimer;
        private readonly Label titleLabel;
        private readonly Label artistLabel;
        private readonly MiniButton prevButton;
        private readonly MiniButton playButton;
        private readonly MiniButton nextButton;
        private readonly MiniButton shuffleButton;
        private readonly MiniButton mixButton;
        private readonly MiniButton likeButton;
        private readonly MiniButton closeButton;
        private readonly ToolTip tooltip;
        private Image currentCover;
        private bool polling;
        private bool closingForExit;
        private string lastArtUrl = string.Empty;
        private int progress;

        public MiniPlayerForm(MainForm main)
        {
            this.main = main;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(430, 124);
            BackColor = Color.FromArgb(27, 27, 31);
            DoubleBuffered = true;
            Font = new Font("Segoe UI", 9f);
            SetStyle(ControlStyles.AllPaintingInWmPaint
                     | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);

            titleLabel = new Label();
            titleLabel.Location = new Point(16, 10);
            titleLabel.Size = new Size(320, 18);
            titleLabel.AutoEllipsis = true;
            titleLabel.UseMnemonic = false;
            titleLabel.BackColor = Color.Transparent;
            titleLabel.ForeColor = Color.White;
            titleLabel.Font = new Font("Segoe UI", 8.75f, FontStyle.Bold);
            titleLabel.Text = "VK Музыка";
            titleLabel.MouseDown += DragStart;
            titleLabel.DoubleClick += delegate { main.ShowMainWindow(); };
            Controls.Add(titleLabel);

            artistLabel = new Label();
            artistLabel.Location = new Point(16, 29);
            artistLabel.Size = new Size(320, 16);
            artistLabel.AutoEllipsis = true;
            artistLabel.UseMnemonic = false;
            artistLabel.BackColor = Color.Transparent;
            artistLabel.ForeColor = Color.FromArgb(206, 208, 218);
            artistLabel.Font = new Font("Segoe UI", 7.5f);
            artistLabel.Text = "Подключение…";
            artistLabel.MouseDown += DragStart;
            artistLabel.DoubleClick += delegate { main.ShowMainWindow(); };
            Controls.Add(artistLabel);

            prevButton = new MiniButton();
            prevButton.Location = new Point(16, 64);
            prevButton.Size = new Size(36, 36);
            prevButton.Glyph = MiniGlyph.Previous;
            prevButton.Click += async delegate
            {
                await main.SendPlayerCommandAsync("prev");
                await DelayAndPoll(600);
            };
            Controls.Add(prevButton);

            playButton = new MiniButton();
            playButton.Location = new Point(56, 60);
            playButton.Size = new Size(44, 44);
            playButton.Glyph = MiniGlyph.Play;
            playButton.Large = true;
            playButton.Click += async delegate
            {
                playButton.Glyph = playButton.Glyph == MiniGlyph.Pause ? MiniGlyph.Play : MiniGlyph.Pause;
                await main.SendPlayerCommandAsync("toggle");
                await DelayAndPoll(400);
            };
            Controls.Add(playButton);

            nextButton = new MiniButton();
            nextButton.Location = new Point(104, 64);
            nextButton.Size = new Size(36, 36);
            nextButton.Glyph = MiniGlyph.Next;
            nextButton.Click += async delegate
            {
                await main.SendPlayerCommandAsync("next");
                await DelayAndPoll(600);
            };
            Controls.Add(nextButton);

            shuffleButton = new MiniButton();
            shuffleButton.Location = new Point(152, 64);
            shuffleButton.Size = new Size(36, 36);
            shuffleButton.Glyph = MiniGlyph.Shuffle;
            shuffleButton.Click += async delegate
            {
                shuffleButton.Active = !shuffleButton.Active;
                await main.SendPlayerCommandAsync("shuffle");
                await DelayAndPoll(500);
            };
            Controls.Add(shuffleButton);

            mixButton = new MiniButton();
            mixButton.Location = new Point(192, 64);
            mixButton.Size = new Size(36, 36);
            mixButton.Glyph = MiniGlyph.Mix;
            mixButton.Click += async delegate
            {
                mixButton.Active = true;
                await main.SendPlayerCommandAsync("mix");
                await DelayAndPoll(900);
            };
            Controls.Add(mixButton);

            likeButton = new MiniButton();
            likeButton.Location = new Point(232, 64);
            likeButton.Size = new Size(36, 36);
            likeButton.Glyph = MiniGlyph.HeartEmpty;
            likeButton.Click += async delegate
            {
                likeButton.Active = !likeButton.Active;
                likeButton.Glyph = likeButton.Active ? MiniGlyph.HeartFull : MiniGlyph.HeartEmpty;
                await main.SendPlayerCommandAsync("like");
                await DelayAndPoll(700);
            };
            Controls.Add(likeButton);

            closeButton = new MiniButton();
            closeButton.Location = new Point(392, 10);
            closeButton.Size = new Size(26, 26);
            closeButton.Glyph = MiniGlyph.Close;
            closeButton.Click += delegate { HideMini(); };
            Controls.Add(closeButton);

            tooltip = new ToolTip();
            tooltip.SetToolTip(prevButton, "Предыдущий трек");
            tooltip.SetToolTip(playButton, "Играть / пауза");
            tooltip.SetToolTip(nextButton, "Следующий трек");
            tooltip.SetToolTip(shuffleButton, "Перемешать");
            tooltip.SetToolTip(mixButton, "Включить VK Микс");
            tooltip.SetToolTip(likeButton, "Добавить в мою музыку");
            tooltip.SetToolTip(closeButton, "Скрыть мини-плеер");

            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem openItem = new ToolStripMenuItem("Открыть VK Музыку");
            openItem.Click += delegate { main.ShowMainWindow(); };
            ToolStripMenuItem shuffleItem = new ToolStripMenuItem("Перемешать");
            shuffleItem.Click += async delegate
            {
                await main.SendPlayerCommandAsync("shuffle");
                await DelayAndPoll(400);
            };
            ToolStripMenuItem mixItem = new ToolStripMenuItem("Включить VK Микс");
            mixItem.Click += async delegate
            {
                await main.SendPlayerCommandAsync("mix");
                await DelayAndPoll(900);
            };
            ToolStripMenuItem hideItem = new ToolStripMenuItem("Скрыть мини-плеер");
            hideItem.Click += delegate { HideMini(); };
            ToolStripMenuItem exitItem = new ToolStripMenuItem("Выход");
            exitItem.Click += delegate { main.ExitApp(); };
            menu.Items.Add(openItem);
            menu.Items.Add(shuffleItem);
            menu.Items.Add(mixItem);
            menu.Items.Add(hideItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);
            ContextMenuStrip = menu;

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 1000;
            timer.Tick += async delegate { await PollAsync(); };

            saveTimer = new System.Windows.Forms.Timer();
            saveTimer.Interval = 450;
            saveTimer.Tick += delegate
            {
                saveTimer.Stop();
                main.SaveMiniBounds(Left, Top);
            };

            LocationChanged += delegate
            {
                saveTimer.Stop();
                saveTimer.Start();
            };

            MouseDown += DragStart;
            DoubleClick += delegate { main.ShowMainWindow(); };

            Recompose();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            Location = main.GetMiniLocation(Size);
            Recompose();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            main.OnMiniVisibilityChanged(true);
            StartPolling();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            if (Width <= 0 || Height <= 0)
            {
                return;
            }

            using (GraphicsPath path = Ui.RoundedRect(new Rectangle(0, 0, Width, Height), 18))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null)
                {
                    old.Dispose();
                }
            }

            if (IsHandleCreated)
            {
                Recompose();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int x = 14;
            int y = Height - 5;
            int width = Width - 28;

            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
            {
                g.FillRectangle(shadow, x, y, width, 4);
            }

            using (SolidBrush track = new SolidBrush(Color.FromArgb(110, 255, 255, 255)))
            {
                g.FillRectangle(track, x, y, width, 3);
            }

            int filled = (int)(width * (Math.Max(0, Math.Min(1000, progress)) / 1000.0));
            if (filled > 0)
            {
                using (SolidBrush foreground = new SolidBrush(Color.White))
                {
                    g.FillRectangle(foreground, x, y, filled, 3);
                }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!closingForExit)
            {
                e.Cancel = true;
                HideMini();
                return;
            }

            timer.Stop();
            saveTimer.Stop();
            base.OnFormClosing(e);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (currentCover != null)
            {
                currentCover.Dispose();
                currentCover = null;
            }

            Image background = BackgroundImage;
            BackgroundImage = null;
            if (background != null)
            {
                background.Dispose();
            }

            base.OnHandleDestroyed(e);
        }

        public void StartPolling()
        {
            if (!timer.Enabled)
            {
                timer.Start();
            }

            PollAsync();
        }

        public void HideMini()
        {
            Hide();
            timer.Stop();
            saveTimer.Stop();
            main.SaveMiniBounds(Left, Top);
            main.OnMiniVisibilityChanged(false);
        }

        public void CloseForExit()
        {
            closingForExit = true;
            timer.Stop();
            saveTimer.Stop();
            Close();
        }

        private async Task PollAsync()
        {
            if (polling || IsDisposed || !Visible)
            {
                return;
            }

            polling = true;
            try
            {
                PlayerState state = await main.GetPlayerStateAsync();
                ApplyState(state);
            }
            catch
            {
                // игнорируем временные ошибки страницы
            }
            finally
            {
                polling = false;
            }
        }

        private async Task DelayAndPoll(int milliseconds)
        {
            await Task.Delay(milliseconds);
            await PollAsync();
        }

        private void ApplyState(PlayerState state)
        {
            if (state == null || !state.Ok || !state.Has)
            {
                titleLabel.Text = "Ничего не играет";
                artistLabel.Text = "VK Музыка";
                playButton.Glyph = MiniGlyph.Play;
                shuffleButton.Active = false;
                mixButton.Active = false;
                likeButton.Active = false;
                likeButton.Glyph = MiniGlyph.HeartEmpty;
                progress = 0;
                LoadCover(string.Empty);
                Invalidate();
                return;
            }

            titleLabel.Text = string.IsNullOrEmpty(state.Title) ? "Без названия" : state.Title;
            artistLabel.Text = string.IsNullOrEmpty(state.Artist) ? "Неизвестный исполнитель" : state.Artist;
            playButton.Glyph = state.Playing ? MiniGlyph.Pause : MiniGlyph.Play;
            shuffleButton.Active = state.Shuffled;
            mixButton.Active = state.Mix;
            likeButton.Active = state.Liked;
            likeButton.Glyph = state.Liked ? MiniGlyph.HeartFull : MiniGlyph.HeartEmpty;
            progress = (int)Math.Max(0, Math.Min(1000, state.Progress * 1000));
            LoadCover(state.Art);
            Invalidate();
        }

        private void LoadCover(string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                if (lastArtUrl.Length > 0)
                {
                    lastArtUrl = string.Empty;
                    SetCover(null);
                }

                return;
            }

            if (string.Equals(url, lastArtUrl, StringComparison.Ordinal))
            {
                return;
            }

            lastArtUrl = url;
            string requested = url;

            Task.Run(delegate { return DownloadImage(requested); })
                .ContinueWith(delegate(Task<Image> task)
                {
                    Image image = task.Result;
                    if (IsDisposed || !IsHandleCreated)
                    {
                        if (image != null)
                        {
                            image.Dispose();
                        }

                        return;
                    }

                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (string.Equals(requested, lastArtUrl, StringComparison.Ordinal))
                            {
                                SetCover(image);
                            }
                            else if (image != null)
                            {
                                image.Dispose();
                            }
                        }));
                    }
                    catch
                    {
                        if (image != null)
                        {
                            image.Dispose();
                        }
                    }
                });
        }

        private static Image DownloadImage(string url)
        {
            try
            {
                using (WebClient client = new WebClient())
                {
                    client.Headers[HttpRequestHeader.UserAgent] =
                        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
                    byte[] data = client.DownloadData(url);
                    using (MemoryStream stream = new MemoryStream(data))
                    using (Image temporary = Image.FromStream(stream))
                    {
                        return new Bitmap(temporary);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private void SetCover(Image image)
        {
            if (currentCover != null)
            {
                currentCover.Dispose();
            }

            currentCover = image;
            Recompose();
        }

        private void Recompose()
        {
            if (Width <= 0 || Height <= 0)
            {
                return;
            }

            Bitmap composed = new Bitmap(Width, Height);
            using (Graphics g = Graphics.FromImage(composed))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                if (currentCover != null)
                {
                    float scale = Math.Max((float)Width / currentCover.Width, (float)Height / currentCover.Height);
                    int drawWidth = (int)Math.Ceiling(currentCover.Width * scale);
                    int drawHeight = (int)Math.Ceiling(currentCover.Height * scale);
                    g.DrawImage(currentCover, (Width - drawWidth) / 2, (Height - drawHeight) / 2, drawWidth, drawHeight);
                }
                else
                {
                    using (LinearGradientBrush brush = new LinearGradientBrush(
                        new Rectangle(0, 0, Width, Height), Color.FromArgb(54, 56, 68), Color.FromArgb(20, 20, 26), 30f))
                    {
                        g.FillRectangle(brush, 0, 0, Width, Height);
                    }

                    using (Font font = new Font("Segoe UI Symbol", Height * 0.50f, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush brush = new SolidBrush(Color.FromArgb(38, 255, 255, 255)))
                    using (StringFormat format = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center
                    })
                    {
                        g.DrawString("\u266B", font, brush,
                            new RectangleF(Width * 0.52f, 0, Width * 0.45f, Height), format);
                    }
                }

                using (LinearGradientBrush scrim = new LinearGradientBrush(
                    new Rectangle(0, 0, Width, Height), Color.FromArgb(188, 8, 8, 12), Color.FromArgb(26, 8, 8, 12), 0f))
                {
                    g.FillRectangle(scrim, 0, 0, Width, Height);
                }

                using (LinearGradientBrush bottom = new LinearGradientBrush(
                    new Rectangle(0, 0, Width, Height), Color.FromArgb(0, 8, 8, 12), Color.FromArgb(96, 8, 8, 12), 90f))
                {
                    g.FillRectangle(bottom, 0, 0, Width, Height);
                }
            }

            Image old = BackgroundImage;
            BackgroundImage = composed;
            if (old != null)
            {
                old.Dispose();
            }
        }

        private void DragStart(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            ReleaseCapture();
            SendMessage(Handle, WmNcLButtonDown, HtCaption, 0);
        }
    }
}
