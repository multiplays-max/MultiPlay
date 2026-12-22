using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

class App : Form {
  static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MultiPlay");
  static readonly string Cfg = Path.Combine(Root, "settings.txt");
  CheckedListBox list = new CheckedListBox { Left=15, Top=36, Width=250, Height=150, CheckOnClick=true };
  TextBox name = new TextBox { Left=15, Top=196, Width=250, MaxLength=30 };
  TextBox game = new TextBox { Left=15, Top=260, Width=350 };
  ComboBox browser = new ComboBox { Left=15, Top=324, Width=170, DropDownStyle=ComboBoxStyle.DropDownList };
  NumericUpDown delay = new NumericUpDown { Left=195, Top=324, Width=170, Minimum=0, Maximum=30, Value=2 };

  static string Dir(string n) { return Path.Combine(Root, "profiles", Regex.Replace(n, @"[^\w-]", "_")); }
  void Lbl(string t, int top) { Controls.Add(new Label { Text=t, Left=15, Top=top, AutoSize=true }); }
  Button Btn(string t, int left, int top, int width, Action a) {
    var b = new Button { Text=t, Left=left, Top=top, Width=width, Height=30 };
    if (a != null) b.Click += (s, e) => a();
    Controls.Add(b); return b;
  }

  App() {
    Text="MultiPlay (keep open while playing)"; ClientSize=new Size(380,420); Font=new Font("Segoe UI",10);
    FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
    Lbl("Accounts (tick the ones to open)", 12); Lbl("Game link (optional)", 236);
    Lbl("Browser", 300); Controls.Add(new Label { Text="Seconds between windows", Left=192, Top=300, AutoSize=true });
    browser.Items.AddRange(new object[] { "Microsoft Edge", "Google Chrome" }); browser.SelectedIndex=0;
    Controls.AddRange(new Control[] { list, name, game, browser, delay });
    Btn("Add", 275, 195, 90, Add);
    Btn("Remove", 275, 36, 90, Remove);
    Btn("Sign out", 275, 72, 90, SignOut);
    var go = Btn("Open selected accounts", 15, 368, 350, null);
    go.Height = 40;
    Load();
    FormClosing += (s, e) => Save();
  }

  void Add() {
    var n = name.Text.Trim();
    if (n == "" || list.Items.Cast<string>().Any(x => string.Equals(Dir(x), Dir(n), StringComparison.OrdinalIgnoreCase))) return;
    list.Items.Add(n, true); name.Clear(); Save();
  }
  bool Wipe(string n) {
    try { if (Directory.Exists(Dir(n))) Directory.Delete(Dir(n), true); return true; }
    catch { MessageBox.Show("Close that account's browser window, then try again."); return false; }
  }
  void SignOut() {
    var n = list.SelectedItem as string;
    if (n != null && MessageBox.Show("Delete the saved sign-in for " + n + "?", "MultiPlay", MessageBoxButtons.YesNo) == DialogResult.Yes) Wipe(n);
  }
  void Remove() {
    var n = list.SelectedItem as string;
    if (n != null && MessageBox.Show("Remove " + n + " and its saved sign-in?", "MultiPlay", MessageBoxButtons.YesNo) == DialogResult.Yes && Wipe(n)) { list.Items.Remove(n); Save(); }
  }
  new void Load() {
    try {
      var l = File.ReadAllLines(Cfg);
      game.Text = l[0]; browser.SelectedIndex = l[1] == "1" ? 1 : 0; delay.Value = int.Parse(l[2]);
      foreach (var a in l.Skip(3)) list.Items.Add(a.Substring(2), a[0] == '1');
    } catch { if (list.Items.Count == 0) { list.Items.Add("Main", true); list.Items.Add("Alt1", true); } }
  }
  void Save() {
    var l = new List<string> { game.Text.Trim(), browser.SelectedIndex.ToString(), ((int)delay.Value).ToString() };
    for (int i = 0; i < list.Items.Count; i++) l.Add((list.GetItemChecked(i) ? "1|" : "0|") + list.Items[i]);
    File.WriteAllLines(Cfg, l);
  }
  async Task Open(Button go) {
    Save(); go.Enabled = false;
    var url = game.Text.Trim();
    if (!Regex.IsMatch(url, @"^https://www\.roblox\.com/[^\s""]*$")) url = "https://www.roblox.com/home";
    var exe = browser.SelectedIndex == 1 ? "chrome.exe" : "msedge.exe";
    foreach (var n in list.CheckedItems.Cast<string>().ToList()) {
      try { Process.Start(exe, "--user-data-dir=\"" + Dir(n) + "\" --no-first-run --new-window \"" + url + "\""); }
      catch { MessageBox.Show("That browser was not found."); break; }
      await Task.Delay((int)delay.Value * 1000);
    }
    go.Enabled = true;
  }

  [STAThread] static void Main() {
    Application.EnableVisualStyles();
    if (Process.GetProcessesByName("RobloxPlayerBeta").Length > 0) { MessageBox.Show("Close every Roblox window, then start MultiPlay again."); return; }
    Directory.CreateDirectory(Root);
    // Holding these names before Roblox starts lets more than one client stay open
    using (new Mutex(true, "ROBLOX_singletonMutex"))
    using (new Mutex(true, "ROBLOX_singletonEvent")) {
      var f = new App();
      var go = f.Controls.OfType<Button>().First(b => b.Text.StartsWith("Open"));
      go.Click += async (s, e) => await f.Open(go);
      Application.Run(f);
    }
  }
}
