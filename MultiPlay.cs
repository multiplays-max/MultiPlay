using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

class App : Form {
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr h, int x, int y, int w, int t, bool repaint);
  static readonly Color Ink = Color.FromArgb(16,20,42), Card = Color.FromArgb(32,39,76), Fg = Color.FromArgb(237,240,255), Sun = Color.FromArgb(255,200,61);
  static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MultiPlay");
  static readonly string Cfg = Path.Combine(Root, "settings.txt");

  CheckedListBox list = new CheckedListBox { Left=20, Top=112, Width=280, Height=140, CheckOnClick=true, IntegralHeight=false, BorderStyle=BorderStyle.None, BackColor=Card, ForeColor=Fg };
  TextBox name = new TextBox { Left=20, Top=262, Width=280, MaxLength=30, BackColor=Card, ForeColor=Fg, BorderStyle=BorderStyle.FixedSingle };
  TextBox game = new TextBox { Left=20, Top=324, Width=380, BackColor=Card, ForeColor=Fg, BorderStyle=BorderStyle.FixedSingle };
  ComboBox browser = new ComboBox { Left=20, Top=386, Width=180, DropDownStyle=ComboBoxStyle.DropDownList, FlatStyle=FlatStyle.Flat, BackColor=Card, ForeColor=Fg };
  NumericUpDown delay = new NumericUpDown { Left=220, Top=386, Width=180, Minimum=0, Maximum=30, Value=2, BackColor=Card, ForeColor=Fg };
  CheckBox auto = new CheckBox { Text="Arrange windows automatically", Left=20, Top=424, AutoSize=true, Checked=true };
  Label status = new Label { Left=22, Top=54, AutoSize=true, ForeColor=Sun, Text="0 Roblox windows open" };
  HashSet<IntPtr> seen = new HashSet<IntPtr>();
  Button go;

  static string Dir(string n) { return Path.Combine(Root, "profiles", Regex.Replace(n, @"[^\w-]", "_")); }
  void Lbl(string t, int left, int top) { Controls.Add(new Label { Text=t, Left=left, Top=top, AutoSize=true }); }
  Button Btn(string t, int left, int top, int w, int h, Action a) {
    var b = new Button { Text=t, Left=left, Top=top, Width=w, Height=h, FlatStyle=FlatStyle.Flat, BackColor=Card, ForeColor=Fg, Cursor=Cursors.Hand };
    b.FlatAppearance.BorderSize = 0;
    b.Click += (s, e) => a();
    Controls.Add(b); return b;
  }

  App() {
    SuspendLayout();
    AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
    Text="MultiPlay"; ClientSize=new Size(420,520); Font=new Font("Segoe UI",10); BackColor=Ink; ForeColor=Fg;
    FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
    Controls.Add(new Label { Text="MultiPlay", Left=54, Top=12, AutoSize=true, Font=new Font("Segoe UI",20,FontStyle.Bold) });
    Lbl("Accounts (tick the ones to open)", 17, 88); Lbl("Game link (optional)", 17, 300);
    Lbl("Browser", 17, 362); Lbl("Seconds between windows", 217, 362);
    browser.Items.AddRange(new object[] { "Microsoft Edge", "Google Chrome" }); browser.SelectedIndex=0;
    Controls.AddRange(new Control[] { status, list, name, game, browser, delay, auto, safe });
    Controls.Add(new Label { Text="Heads up: bans can happen,\nso stick to alt accounts \u263A", Left=215, Top=22, AutoSize=true, ForeColor=Color.Silver, Font=new Font("Segoe UI",8.5f) });
    Btn("Remove", 310, 112, 90, 30, () => Forget(true));
    Btn("Sign out", 310, 150, 90, 30, () => Forget(false));
    Btn("Add", 310, 260, 90, 28, Add);
    go = Btn("Open selected", 20, 458, 150, 44, async () => await Open());
    go.BackColor = Sun; go.ForeColor = Ink; go.Font = new Font("Segoe UI", 11, FontStyle.Bold);
    Btn("Arrange", 316, 458, 84, 44, Arrange);
    Btn("Close selected", 178, 458, 130, 44, CloseSelected);
    Btn("Select all", 310, 224, 90, 30, () => {
      bool tick = list.CheckedItems.Count < list.Items.Count;
      for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, tick);
    });
    name.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Add(); } };
    ResumeLayout(false); PerformLayout();
    Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
    Controls.Add(new PictureBox { Image=Icon.ToBitmap(), Left=18, Top=16, Width=34, Height=34, SizeMode=PictureBoxSizeMode.Zoom });
    Btn("Nickname", 310, 188, 90, 30, Rename);
    list.FormattingEnabled = true;
    list.Format += (s, e) => { var n = (string)e.ListItem; e.Value = Title(n) + (Playing(n) ? "  \u25CF playing" : ""); };
    Restore();
    var timer = new System.Windows.Forms.Timer { Interval=2000 };
    timer.Tick += (s, e) => Watch();
    timer.Start();
    FormClosing += (s, e) => Save();
  }

  CheckBox safe = new CheckBox { Text="Safe mode (max 2)", Left=262, Top=424, AutoSize=true, Checked=true };
  [StructLayout(LayoutKind.Sequential, Pack=1)] struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential, Pack=1)] struct Props { public int flags; public RECT dest, source; public byte opacity; public int visible, clientOnly; }
  [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
  [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
  [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref Props p);
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
  List<IntPtr> shown = new List<IntPtr>(), thumbs = new List<IntPtr>();
  List<Rectangle> cells = new List<Rectangle>();

  // live previews drawn by Windows itself; nothing touches the Roblox process
  void Previews(List<IntPtr> w) {
    if (w.SequenceEqual(shown)) return;
    foreach (var t in thumbs) DwmUnregisterThumbnail(t);
    thumbs.Clear(); cells.Clear(); shown = w;
    float z = ClientSize.Width / 420f;
    int n = w.Count, cols = n > 3 ? (n + 1) / 2 : Math.Max(2, n), rows = (n + cols - 1) / cols;
    ClientSize = new Size(ClientSize.Width, (int)((520 + rows * 116) * z));
    for (int i = 0; i < n; i++) {
      var c = new Rectangle((int)((20 + i % cols * (380f / cols)) * z), (int)((516 + i / cols * 116) * z), (int)((380f / cols - 8) * z), (int)(92 * z));
      cells.Add(c);
      IntPtr t;
      if (DwmRegisterThumbnail(Handle, w[i], out t) != 0) continue;
      var p = new Props { flags = 0x19, dest = new RECT { L = c.Left, T = c.Top, R = c.Right, B = c.Bottom }, visible = 1, clientOnly = 1 };
      DwmUpdateThumbnailProperties(t, ref p);
      thumbs.Add(t);
    }
    var a = Screen.FromControl(this).WorkingArea;
    if (Bottom > a.Bottom) Top = Math.Max(a.Top, a.Bottom - Height);
    Invalidate();
  }
  protected override void OnPaint(PaintEventArgs e) {
    base.OnPaint(e);
    for (int i = 0; i < cells.Count; i++) {
      using (var brush = new SolidBrush(Card)) e.Graphics.FillRectangle(brush, cells[i]);
      TextRenderer.DrawText(e.Graphics, Title(Owner(shown[i])) ?? "Window " + (i + 1), Font, new Point(cells[i].Left, cells[i].Bottom + 2), Fg);
    }
  }
  protected override void OnMouseClick(MouseEventArgs e) {
    base.OnMouseClick(e);
    for (int i = 0; i < cells.Count; i++)
      if (cells[i].Contains(e.Location) && e.Button == MouseButtons.Right) {
        var menu = new ContextMenuStrip(); var h = shown[i];
        foreach (string n in list.Items) { var pick = n; menu.Items.Add(Title(n), null, (a, b) => { owner[h] = pick; status.Text = ""; Watch(); }); }
        menu.Show(this, e.Location);
      }
      else if (cells[i].Contains(e.Location)) { if (IsIconic(shown[i])) ShowWindow(shown[i], 9); SetForegroundWindow(shown[i]); }
  }

  Dictionary<string, string> nick = new Dictionary<string, string>();
  Dictionary<IntPtr, string> owner = new Dictionary<IntPtr, string>();
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  string Title(string n) { string k; return n != null && nick.TryGetValue(n, out k) ? n + " (" + k + ")" : n; }
  bool Playing(string n) { return shown.Any(h => owner.ContainsKey(h) && owner[h] == n); }

  // find which account's browser started this Roblox window
  string Owner(IntPtr h) {
    string who;
    if (owner.TryGetValue(h, out who)) return who;
    try {
      uint pid; GetWindowThreadProcessId(h, out pid);
      var procs = new Dictionary<uint, ManagementBaseObject>();
      using (var q = new ManagementObjectSearcher("SELECT ProcessId, ParentProcessId, CommandLine FROM Win32_Process"))
        foreach (ManagementBaseObject p in q.Get()) procs[(uint)p["ProcessId"]] = p;
      ManagementBaseObject cur;
      for (int i = 0; i < 6 && who == null && procs.TryGetValue(pid, out cur); i++) {
        var cmd = cur["CommandLine"] as string ?? "";
        who = list.Items.Cast<string>().FirstOrDefault(n => Regex.IsMatch(cmd, Regex.Escape(Dir(n)) + @"(?![\w-])", RegexOptions.IgnoreCase));
        pid = (uint)cur["ParentProcessId"];
      }
    } catch { }
    owner[h] = who;
    return who;
  }
  void Rename() {
    var n = list.SelectedItem as string;
    var k = name.Text.Trim();
    if (n == null || (k == "" && !nick.ContainsKey(n))) { MessageBox.Show("Click an account, type a nickname in the box under the list, then press Nickname."); return; }
    if (k == "") nick.Remove(n); else nick[n] = k;
    name.Clear(); Save(); list.Invalidate(); Invalidate();
  }

  void CloseSelected() {
    var picks = list.CheckedItems.Cast<string>().ToList();
    if (picks.Count == 0 || MessageBox.Show("Close " + picks.Count + " selected account(s)? Their games will end.", "MultiPlay", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
    // games first: the browser windows are needed to tell which game is whose
    foreach (var h in Clients()) if (picks.Contains(Owner(h))) {
      uint pid; GetWindowThreadProcessId(h, out pid);
      try { Process.GetProcessById((int)pid).Kill(); } catch { }
    }
    try {
      using (var q = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name='msedge.exe' OR Name='chrome.exe'"))
        foreach (ManagementBaseObject p in q.Get()) {
          var cmd = p["CommandLine"] as string ?? "";
          if (picks.Any(n => Regex.IsMatch(cmd, Regex.Escape(Dir(n)) + @"(?![\w-])", RegexOptions.IgnoreCase)))
            try { Process.GetProcessById((int)(uint)p["ProcessId"]).CloseMainWindow(); } catch { }
        }
    } catch { }
  }

  static List<IntPtr> Clients() {
    return Process.GetProcessesByName("RobloxPlayerBeta").OrderBy(p => p.Id).Select(p => p.MainWindowHandle).Where(h => h != IntPtr.Zero).ToList();
  }
  void Arrange() {
    var w = Clients(); if (w.Count == 0) return;
    var a = Screen.FromControl(this).WorkingArea;
    int cols = (int)Math.Ceiling(Math.Sqrt(w.Count)), rows = (int)Math.Ceiling(w.Count / (double)cols);
    for (int i = 0; i < w.Count; i++) {
      ShowWindow(w[i], 9);
      MoveWindow(w[i], a.X + i % cols * (a.Width / cols), a.Y + i / cols * (a.Height / rows), a.Width / cols, a.Height / rows, true);
    }
  }
  void Watch() {
    var w = Clients();
    Previews(w);
    var playing = w.Select(h => Owner(h)).Where(x => x != null).Distinct().Select(x => Title(x)).ToArray();
    var text = w.Count + (w.Count == 1 ? " window open" : " windows open") + (playing.Length > 0 ? ": " + string.Join(", ", playing) : "");
    if (status.Text != text) { status.Text = text; list.Invalidate(); Invalidate(); }
    bool isNew = w.Any(h => !seen.Contains(h));
    seen = new HashSet<IntPtr>(w);
    if (isNew && auto.Checked && w.Count > 1) Arrange();
  }

  void Add() {
    var n = name.Text.Trim();
    if (n == "" || list.Items.Cast<string>().Any(x => string.Equals(Dir(x), Dir(n), StringComparison.OrdinalIgnoreCase))) return;
    list.Items.Add(n, true); name.Clear(); Save();
  }
  void Forget(bool remove) {
    var n = list.SelectedItem as string;
    if (n == null) { MessageBox.Show("Click an account first."); return; }
    var q = remove ? "Remove " + n + " and its saved sign-in?" : "Delete the saved sign-in for " + n + "?";
    if (MessageBox.Show(q, "MultiPlay", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
    try { if (Directory.Exists(Dir(n))) Directory.Delete(Dir(n), true); }
    catch { MessageBox.Show("Close that account's browser window, then try again."); return; }
    if (remove) { nick.Remove(n); list.Items.Remove(n); Save(); }
  }
  void Restore() {
    try {
      var l = File.ReadAllLines(Cfg);
      var o = l[2].Split(new char[] { ',' });
      game.Text = l[0]; browser.SelectedIndex = l[1] == "1" ? 1 : 0; delay.Value = int.Parse(o[0]);
      auto.Checked = o.Length < 2 || o[1] == "1";
      safe.Checked = o.Length < 3 || o[2] == "1";
      foreach (var a in l.Skip(3)) {
        var f = a.Substring(2).Split(new char[] { '\t' });
        list.Items.Add(f[0], a[0] == '1');
        if (f.Length > 1) nick[f[0]] = f[1];
      }
    } catch { if (list.Items.Count == 0) { list.Items.Add("Main", true); list.Items.Add("Alt1", true); } }
  }
  void Save() {
    var l = new List<string> { game.Text.Trim(), browser.SelectedIndex.ToString(), (int)delay.Value + "," + (auto.Checked ? "1" : "0") + "," + (safe.Checked ? "1" : "0") };
    for (int i = 0; i < list.Items.Count; i++) l.Add((list.GetItemChecked(i) ? "1|" : "0|") + list.Items[i] + (nick.ContainsKey((string)list.Items[i]) ? "\t" + nick[(string)list.Items[i]] : ""));
    File.WriteAllLines(Cfg, l);
  }
  async Task Open() {
    Save(); go.Enabled = false;
    var url = game.Text.Trim();
    if (!Regex.IsMatch(url, @"^https://www\.roblox\.com/[^\s""]*$")) url = "https://www.roblox.com/home";
    var exe = browser.SelectedIndex == 1 ? "chrome.exe" : "msedge.exe";
    var picks = list.CheckedItems.Cast<string>().Where(n => !Playing(n)).ToList();
    int wait = (int)delay.Value;
    if (safe.Checked) {
      int room = Math.Max(0, 2 - Clients().Count);
      if (picks.Count > room) {
        var answer = MessageBox.Show("Safe mode allows 2 windows. Open all " + picks.Count + " anyway?\n\nYes: open all\nNo: stay at the limit", "MultiPlay", MessageBoxButtons.YesNoCancel);
        if (answer == DialogResult.Cancel) { go.Enabled = true; return; }
        if (answer == DialogResult.No) picks = picks.Take(room).ToList();
      }
      wait = Math.Max(wait, 10);
    }
    foreach (var n in picks) {
      try { Process.Start(exe, "--user-data-dir=\"" + Dir(n) + "\" --no-first-run --new-window \"" + url + "\""); }
      catch { MessageBox.Show("That browser was not found."); break; }
      await Task.Delay(wait * 1000);
    }
    go.Enabled = true;
  }

  static bool CloseRoblox() {
    var running = Process.GetProcessesByName("RobloxPlayerBeta");
    if (running.Length == 0) return true;
    if (MessageBox.Show("Roblox is still running, possibly in the background. Close it now? Any open game will end.", "MultiPlay", MessageBoxButtons.YesNo) != DialogResult.Yes) return false;
    foreach (var p in running) try { p.Kill(); } catch { }
    for (int i = 0; i < 25; i++) {
      if (Process.GetProcessesByName("RobloxPlayerBeta").Length == 0) return true;
      Thread.Sleep(200);
    }
    MessageBox.Show("Could not close Roblox. Press Ctrl+Shift+Esc, end every Roblox task, then try again.");
    return false;
  }

  [STAThread] static void Main() {
    try { Start(); }
    catch (Exception ex) { MessageBox.Show(ex.Message, "MultiPlay error"); }
  }
  static void Start() {
    SetProcessDPIAware();
    Application.EnableVisualStyles();
    if (!CloseRoblox()) return;
    Directory.CreateDirectory(Root);
    // Holding these names before Roblox starts lets more than one client stay open
    Mutex a = null, b = null;
    for (int n = 0; b == null; n++) {
      try {
        if (a == null) a = new Mutex(true, "ROBLOX_singletonMutex");
        b = new Mutex(true, "ROBLOX_singletonEvent");
      } catch (WaitHandleCannotBeOpenedException) {
        // another program still has the lock open: often a leftover Roblox helper
        foreach (var p in Process.GetProcessesByName("RobloxCrashHandler")) try { p.Kill(); } catch { }
        if (n == 25) {
          MessageBox.Show("Something is still holding Roblox's lock. Restart your PC, then open MultiPlay before Roblox.", "MultiPlay");
          return;
        }
        Thread.Sleep(200);
      }
    }
    using (a) using (b) Application.Run(new App());
  }
}
