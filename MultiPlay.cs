using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

class Account { public string Id, Nick = ""; public override string ToString() { return Nick == "" ? Id : Id + " (" + Nick + ")"; } }

class App : Form {
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MultiPlay");
  static readonly string Cfg = Path.Combine(Root, "switcher.txt");
  static readonly Color Ink = Color.FromArgb(16,20,42), Card = Color.FromArgb(32,39,76), Fg = Color.FromArgb(237,240,255), Sun = Color.FromArgb(255,200,61);
  ListBox list = new ListBox { Left=20, Top=84, Width=260, Height=160, BorderStyle=BorderStyle.None, BackColor=Card, ForeColor=Fg, IntegralHeight=false };
  TextBox name = new TextBox { Left=20, Top=254, Width=260, MaxLength=30, BackColor=Card, ForeColor=Fg };
  TextBox game = new TextBox { Left=20, Top=318, Width=360, BackColor=Card, ForeColor=Fg };
  ComboBox browser = new ComboBox { Left=20, Top=356, Width=360, DropDownStyle=ComboBoxStyle.DropDownList, FlatStyle=FlatStyle.Flat, BackColor=Card, ForeColor=Fg };
  ToolTip tips = new ToolTip();

  static string Dir(string id) { return Path.Combine(Root, "profiles", Regex.Replace(id, @"[^\w-]", "_")); }
  Account Picked() { var a = list.SelectedItem as Account; if (a == null) MessageBox.Show("Click an account first."); return a; }
  Button Btn(string text, string note, int x, int y, int w, int h, Action act) {
    var b = new Button { Text=text, Left=x, Top=y, Width=w, Height=h, FlatStyle=FlatStyle.Flat, BackColor=Card, ForeColor=Fg, Cursor=Cursors.Hand };
    b.FlatAppearance.BorderSize = 0; b.Click += (s, e) => act(); tips.SetToolTip(b, note); Controls.Add(b); return b;
  }

  App() {
    SuspendLayout();
    AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
    Text="MultiPlay"; ClientSize=new Size(400,460); Font=new Font("Segoe UI",10); BackColor=Ink; ForeColor=Fg;
    FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
    Controls.Add(new Label { Text="MultiPlay", Left=16, Top=10, AutoSize=true, Font=new Font("Segoe UI",20,FontStyle.Bold) });
    Controls.Add(new Label { Text="Switch between your Roblox accounts", Left=20, Top=54, AutoSize=true, ForeColor=Sun });
    Controls.Add(new Label { Text="Game link (optional)", Left=17, Top=294, AutoSize=true });
    browser.Items.AddRange(new object[] { "Microsoft Edge", "Google Chrome" }); browser.SelectedIndex = 0;
    Controls.AddRange(new Control[] { list, name, game, browser });
    Btn("Add", "Adds the name in the box as an account.", 290, 252, 90, 28, Add);
    Btn("Nickname", "Click an account, type a nickname in the box, then press this.", 290, 84, 90, 30, Rename);
    Btn("Sign out", "Forgets this account's sign-in.", 290, 122, 90, 30, () => { var a = Picked(); if (a != null) Wipe(a); });
    Btn("Remove", "Removes this account and its sign-in.", 290, 160, 90, 30, () => { var a = Picked(); if (a != null && Wipe(a)) { list.Items.Remove(a); Save(); } });
    var go = Btn("Play as this account", "Opens this account in its own browser window.", 20, 400, 360, 44, Play);
    go.BackColor = Sun; go.ForeColor = Ink; go.Font = new Font("Segoe UI", 11, FontStyle.Bold);
    list.DoubleClick += (s, e) => Play();
    ResumeLayout(false); PerformLayout();
    Restore();
    FormClosing += (s, e) => Save();
  }

  void Add() {
    var id = name.Text.Trim();
    if (id == "" || list.Items.Cast<Account>().Any(a => string.Equals(Dir(a.Id), Dir(id), StringComparison.OrdinalIgnoreCase))) return;
    list.SelectedIndex = list.Items.Add(new Account { Id = id }); name.Clear(); Save();
  }
  void Rename() {
    var a = Picked(); if (a == null) return;
    a.Nick = name.Text.Trim(); list.Items[list.SelectedIndex] = a; name.Clear(); Save();
  }
  bool Wipe(Account a) {
    if (MessageBox.Show("Delete the saved sign-in for " + a + "?", "MultiPlay", MessageBoxButtons.YesNo) != DialogResult.Yes) return false;
    try { if (Directory.Exists(Dir(a.Id))) Directory.Delete(Dir(a.Id), true); return true; }
    catch { MessageBox.Show("Close that account's browser window, then try again."); return false; }
  }
  void Play() {
    var a = Picked(); if (a == null) return;
    var running = Process.GetProcessesByName("RobloxPlayerBeta");
    if (running.Length > 0) {
      if (MessageBox.Show("Close the current Roblox game and switch to " + a + "?", "MultiPlay", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
      foreach (var p in running) try { p.Kill(); } catch { }
    }
    var url = game.Text.Trim();
    if (!Regex.IsMatch(url, @"^https://www\.roblox\.com/[^\s""]*$")) url = "https://www.roblox.com/home";
    try { Process.Start(browser.SelectedIndex == 1 ? "chrome.exe" : "msedge.exe", "--user-data-dir=\"" + Dir(a.Id) + "\" --no-first-run --new-window \"" + url + "\""); }
    catch { MessageBox.Show("That browser was not found."); }
    Save();
  }
  void Restore() {
    try {
      if (File.Exists(Cfg)) {
        var l = File.ReadAllLines(Cfg);
        game.Text = l[0]; browser.SelectedIndex = l[1] == "1" ? 1 : 0;
        foreach (var f in l.Skip(2).Select(x => x.Split(new char[] { '\t' }))) list.Items.Add(new Account { Id = f[0], Nick = f.Length > 1 ? f[1] : "" });
      } else {
        // bring accounts and nicknames over from the earlier version
        foreach (var f in File.ReadAllLines(Path.Combine(Root, "settings.txt")).Skip(3).Select(x => x.Substring(2).Split(new char[] { '\t' })))
          list.Items.Add(new Account { Id = f[0], Nick = f.Length > 1 ? f[1] : "" });
      }
    } catch { }
    if (list.Items.Count > 0) list.SelectedIndex = 0;
  }
  void Save() {
    Directory.CreateDirectory(Root);
    File.WriteAllLines(Cfg, new[] { game.Text.Trim(), browser.SelectedIndex.ToString() }.Concat(list.Items.Cast<Account>().Select(a => a.Id + "\t" + a.Nick)).ToArray());
  }
  [STAThread] static void Main() {
    SetProcessDPIAware(); Application.EnableVisualStyles();
    try { Application.Run(new App()); } catch (Exception ex) { MessageBox.Show(ex.Message, "MultiPlay error"); }
  }
}
