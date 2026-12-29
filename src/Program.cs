// OSTool - Steam 家庭共享「同时玩」一键助手
// 单文件 WinForms 程序，内嵌 OpenSteamTool 1.6.0 的 3 个 DLL
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace OSTool
{
    // ---------------------------------------------------------------- 数据模型
    internal class Game
    {
        public long Id;
        public string Name;
        public Game() { }
        public Game(long id, string name) { Id = id; Name = name; }
        public override string ToString() { return Name + "  (" + Id + ")"; }
    }

    internal static class Cfg
    {
        public static string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OSTool");
        public static string SteamDir = "";
        public static string ManifestUrl = "20770407";
        public static bool WriteLua = false;
        public static bool FamilyShare = true;
        public static List<Game> Games = new List<Game>();
        public static int WinW = 920;
        public static int WinH = 660;

        public static string CfgPath { get { return Path.Combine(DataDir, "config.ini"); } }

        public static void Load()
        {
            try
            {
                if (!File.Exists(CfgPath)) return;
                string[] lines = File.ReadAllLines(CfgPath, Encoding.UTF8);
                foreach (string raw in lines)
                {
                    string l = raw.Trim();
                    if (l.Length == 0) continue;
                    int eq = l.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = l.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = l.Substring(eq + 1);
                    if (k == "steam") SteamDir = v;
                    else if (k == "manifest") ManifestUrl = v;
                    else if (k == "writelua") WriteLua = (v == "1");
                    else if (k == "familyshare") FamilyShare = (v == "1");
                    else if (k == "winw") { int w; if (int.TryParse(v, out w) && w > 700) WinW = w; }
                    else if (k == "winh") { int h; if (int.TryParse(v, out h) && h > 500) WinH = h; }
                    else if (k == "game")
                    {
                        int bar = v.IndexOf('|');
                        long id;
                        if (bar > 0 && long.TryParse(v.Substring(0, bar), out id))
                            Games.Add(new Game(id, v.Substring(bar + 1)));
                    }
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("v=1");
                sb.AppendLine("steam=" + SteamDir);
                sb.AppendLine("manifest=" + ManifestUrl);
                sb.AppendLine("writelua=" + (WriteLua ? "1" : "0"));
                sb.AppendLine("familyshare=" + (FamilyShare ? "1" : "0"));
                sb.AppendLine("winw=" + WinW);
                sb.AppendLine("winh=" + WinH);
                foreach (Game g in Games) sb.AppendLine("game=" + g.Id + "|" + g.Name);
                File.WriteAllText(CfgPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
    }

    // ---------------------------------------------------------------- 迷你 JSON
    internal class Json
    {
        private string s;
        private int i;

        public static object Parse(string text)
        {
            Json j = new Json();
            j.s = text;
            j.i = 0;
            j.Ws();
            return j.Val();
        }

        private void Ws()
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }

        private object Val()
        {
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return Obj();
            if (c == '[') return Arr();
            if (c == '"') return Str();
            if (c == 't') { i += 4; return true; }
            if (c == 'f') { i += 5; return false; }
            if (c == 'n') { i += 4; return null; }
            return Num();
        }

        private Dictionary<string, object> Obj()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            i++;
            Ws();
            if (i < s.Length && s[i] == '}') { i++; return d; }
            while (i < s.Length)
            {
                Ws();
                string k = Str();
                Ws();
                if (i < s.Length && s[i] == ':') i++;
                Ws();
                d[k] = Val();
                Ws();
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; break; }
                break;
            }
            return d;
        }

        private List<object> Arr()
        {
            List<object> l = new List<object>();
            i++;
            Ws();
            if (i < s.Length && s[i] == ']') { i++; return l; }
            while (i < s.Length)
            {
                Ws();
                l.Add(Val());
                Ws();
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; break; }
                break;
            }
            return l;
        }

        private string Str()
        {
            StringBuilder sb = new StringBuilder();
            if (i < s.Length && s[i] == '"') i++;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"') { i++; break; }
                if (c == '\\' && i + 1 < s.Length)
                {
                    i++;
                    char e = s[i];
                    if (e == 'n') sb.Append('\n');
                    else if (e == 't') sb.Append('\t');
                    else if (e == 'r') sb.Append('\r');
                    else if (e == 'b') sb.Append('\b');
                    else if (e == 'f') sb.Append('\f');
                    else if (e == 'u')
                    {
                        if (i + 4 < s.Length)
                        {
                            string hex = s.Substring(i + 1, 4);
                            int code;
                            if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out code))
                                sb.Append((char)code);
                            i += 4;
                        }
                    }
                    else sb.Append(e);
                    i++;
                }
                else { sb.Append(c); i++; }
            }
            return sb.ToString();
        }

        private double Num()
        {
            int st = i;
            while (i < s.Length && ("-+.eE0123456789".IndexOf(s[i]) >= 0)) i++;
            double d = 0;
            double.TryParse(s.Substring(st, i - st), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out d);
            return d;
        }
    }

    // ---------------------------------------------------------------- TOML 小工具
    internal class TomlDoc
    {
        public List<string> Order = new List<string>();
        public Dictionary<string, List<string>> Body = new Dictionary<string, List<string>>();
        public List<string> Preamble = new List<string>();

        public static TomlDoc Parse(string text)
        {
            TomlDoc doc = new TomlDoc();
            string cur = "";
            int pending = 0;
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            foreach (string line in lines)
            {
                string t = line.Trim();
                if (t.Length > 2 && t[0] == '[' && t[t.Length - 1] == ']' && t[1] != '[')
                {
                    pending = 0;
                    cur = t.Substring(1, t.Length - 2).Trim().ToLowerInvariant();
                    if (!doc.Body.ContainsKey(cur))
                    {
                        doc.Order.Add(cur);
                        doc.Body[cur] = new List<string>();
                    }
                    continue;
                }
                List<string> target = cur.Length == 0 ? doc.Preamble : doc.Body[cur];
                if (t.Length == 0) { pending++; continue; }
                while (pending > 0)
                {
                    if (target.Count == 0) { pending = 0; break; }
                    target.Add("");
                    pending--;
                }
                target.Add(line);
            }
            return doc;
        }

        public List<string> Sec(string name)
        {
            name = name.ToLowerInvariant();
            if (!Body.ContainsKey(name))
            {
                Order.Add(name);
                Body[name] = new List<string>();
            }
            return Body[name];
        }

        public void SetKey(string sec, string key, string value)
        {
            List<string> lines = Sec(sec);
            string pat = "^\\s*#?\\s*" + Regex.Escape(key) + "\\s*=";
            for (int k = lines.Count - 1; k >= 0; k--)
                if (Regex.IsMatch(lines[k], pat, RegexOptions.IgnoreCase)) lines.RemoveAt(k);
            lines.Add(key + " = " + value);
        }

        public string Render()
        {
            List<string> all = new List<string>();
            foreach (string l in Preamble) all.Add(l);
            foreach (string sec in Order)
            {
                all.Add("");
                all.Add("[" + sec + "]");
                foreach (string l in Body[sec]) all.Add(l);
            }
            StringBuilder sb = new StringBuilder();
            bool prevBlank = true;
            foreach (string l in all)
            {
                string t = l.TrimEnd();
                if (t.Length == 0)
                {
                    if (prevBlank) continue;
                    prevBlank = true;
                }
                else prevBlank = false;
                sb.AppendLine(t);
            }
            return sb.ToString();
        }
    }


    // ---------------------------------------------------------------- VDF 读写（localconfig.vdf）
    internal class KvNode
    {
        public string Key;
        public string Value;
        public List<KvNode> Children = new List<KvNode>();
        public int KeyStart, KeyEnd;
        public int ValueStart = -1, ValueEnd = -1;
        public int OpenBrace = -1, CloseBrace = -1;
    }

    internal static class Vdf
    {
        public static KvNode Parse(string s)
        {
            int i = 0;
            return Node(s, ref i);
        }

        private static void Ws(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }

        private static string Quoted(string s, ref int i)
        {
            StringBuilder sb = new StringBuilder();
            i++;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    i++;
                    char e = s[i];
                    if (e == 'n') sb.Append('\n');
                    else if (e == 't') sb.Append('\t');
                    else sb.Append(e);
                    i++;
                    continue;
                }
                if (c == '"') { i++; break; }
                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        private static KvNode Node(string s, ref int i)
        {
            KvNode n = new KvNode();
            Ws(s, ref i);
            if (i >= s.Length) return n;
            if (s[i] == '"')
            {
                n.KeyStart = i;
                n.Key = Quoted(s, ref i);
                n.KeyEnd = i;
            }
            else
            {
                int st = i;
                while (i < s.Length && s[i] != ' ' && s[i] != '\t' && s[i] != '\r' && s[i] != '\n' && s[i] != '{' && s[i] != '}') i++;
                n.Key = s.Substring(st, i - st);
                n.KeyStart = st;
                n.KeyEnd = i;
            }
            Ws(s, ref i);
            if (i < s.Length && s[i] == '{')
            {
                n.OpenBrace = i;
                i++;
                while (i < s.Length)
                {
                    Ws(s, ref i);
                    if (i >= s.Length) break;
                    if (s[i] == '}') { n.CloseBrace = i; i++; break; }
                    KvNode c = Node(s, ref i);
                    if (c != null && c.Key != null && c.Key.Length > 0) n.Children.Add(c);
                }
            }
            else if (i < s.Length && s[i] == '"')
            {
                n.ValueStart = i;
                n.Value = Quoted(s, ref i);
                n.ValueEnd = i;
            }
            return n;
        }

        public static KvNode Find(KvNode n, params string[] path)
        {
            KvNode cur = n;
            foreach (string p in path)
            {
                KvNode next = null;
                if (cur == null) return null;
                foreach (KvNode c in cur.Children)
                    if (string.Equals(c.Key, p, StringComparison.OrdinalIgnoreCase)) { next = c; break; }
                if (next == null) return null;
                cur = next;
            }
            return cur;
        }

        public static KvNode Apps(string text)
        {
            KvNode root = Parse(text);
            return Find(root, "Software", "Valve", "Steam", "apps");
        }

        private static int LineStart(string s, int pos)
        {
            int k = s.LastIndexOf('\n', Math.Max(0, pos - 1));
            return k < 0 ? 0 : k + 1;
        }

        private static int LineAfter(string s, int pos)
        {
            int k = s.IndexOf('\n', pos);
            return k < 0 ? s.Length : k + 1;
        }

        private static string IndentOf(string s, int pos)
        {
            int ls = LineStart(s, pos);
            int k = ls;
            while (k < s.Length && (s[k] == ' ' || s[k] == '\t')) k++;
            return s.Substring(ls, k - ls);
        }

        private static string Esc(string v)
        {
            return v.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        // 把某 appid 的 LaunchOptions 设成 newValue（空字符串=删除这项）。返回新文本；结构不认识时返回 null
        public static string SetLaunch(string text, long appid, string newValue)
        {
            KvNode root = Parse(text);
            KvNode apps = Find(root, "Software", "Valve", "Steam", "apps");
            if (apps == null) return null;
            string nl = text.Contains("\r\n") ? "\r\n" : "\n";
            KvNode app = null;
            foreach (KvNode c in apps.Children)
                if (c.Key == appid.ToString()) { app = c; break; }

            if (app != null)
            {
                KvNode lo = null;
                foreach (KvNode c in app.Children)
                    if (string.Equals(c.Key, "LaunchOptions", StringComparison.OrdinalIgnoreCase)) { lo = c; break; }
                string childIndent = IndentOf(text, app.CloseBrace) + "\t";
                if (lo != null)
                {
                    if (newValue.Length == 0)
                    {
                        int st = LineStart(text, lo.KeyStart);
                        int en = LineAfter(text, lo.KeyEnd);
                        return text.Remove(st, en - st);
                    }
                    return text.Substring(0, lo.ValueStart) + "\"" + Esc(newValue) + "\"" + text.Substring(lo.ValueEnd);
                }
                if (newValue.Length == 0) return text;
                string ins = childIndent + "\"LaunchOptions\"\t\t\"" + Esc(newValue) + "\"" + nl;
                // 插在 app 的开括号行之后（若同一行有内容则用换行兜底）
                int at = LineAfter(text, app.OpenBrace);
                if (at == app.OpenBrace + 1) ins = nl + ins;
                return text.Insert(at, ins);
            }
            if (newValue.Length == 0) return text;
            string ci = IndentOf(text, apps.CloseBrace) + "\t";
            string gi = ci + "\t";
            int pos = LineStart(text, apps.CloseBrace);
            StringBuilder b = new StringBuilder();
            b.Append(ci).Append("\"").Append(appid).Append("\"").Append(nl);
            b.Append(ci).Append("{").Append(nl);
            b.Append(gi).Append("\"LaunchOptions\"\t\t\"").Append(Esc(newValue)).Append("\"").Append(nl);
            b.Append(ci).Append("}").Append(nl);
            return text.Insert(pos, b.ToString());
        }

        public static string GetLaunch(KvNode apps, long appid)
        {
            if (apps == null) return "";
            foreach (KvNode c in apps.Children)
            {
                if (c.Key != appid.ToString()) continue;
                foreach (KvNode k in c.Children)
                    if (string.Equals(k.Key, "LaunchOptions", StringComparison.OrdinalIgnoreCase)) return k.Value ?? "";
            }
            return "";
        }
    }

    // ---------------------------------------------------------------- 主窗口
    internal class MainForm : Form
    {
        private TextBox txtSteam, txtState, txtLog, txtTerm, txtManual, txtToml, txtRunlog, txtExtra;
        private Button btnSaveToml, btnLoadToml, btnSaveLua, btnOpenLuaExtra, btnBatch;
        private Button btnBrowse, btnDetect, btnInstall, btnRestart, btnUninstall;
        private Button btnSearch, btnAddFound, btnAddManual, btnDelGame, btnClearGames;
        private Button btnImportLib, btnSave, btnExport, btnImportCfg;
        private Button btnOpenSteam, btnOpenLua, btnOpenLogs, btnRefreshLog;
        private ListBox lstFound;
        private ListView lvGames;
        private GroupBox gbAdd;
        private CheckBox chkLua, chkFS, chkRealAppid;
        private Button btnNetFix;
        private ComboBox cboManifest;
        private TabControl tabs;
        private ToolTip tip;

        private static readonly string[] PayloadNames = { "dwmapi.dll", "xinput1_4.dll", "OpenSteamTool.dll" };
        internal const string KernelVersion = "1.6.0";

        public MainForm()
        {
            Text = "SteamTools++++ · Steam 家庭共享工具  v1.4";
            ClientSize = new Size(920, 660);
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(900, 620);
            Load += delegate { ClientSize = new Size(Cfg.WinW, Cfg.WinH); };
            FormClosing += delegate
            {
                Cfg.WinW = ClientSize.Width;
                Cfg.WinH = ClientSize.Height;
                Cfg.Save();
            };
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point, 134);
            AutoScaleMode = AutoScaleMode.Font;
            Icon = LoadIcon();
            BuildUi();
            Cfg.Load();
            if (Cfg.SteamDir.Length > 0) txtSteam.Text = Cfg.SteamDir;
            else txtSteam.Text = DetectSteam();
            SyncGamesToList();
            chkLua.Checked = Cfg.WriteLua;
            chkLua.CheckedChanged += delegate { Cfg.WriteLua = chkLua.Checked; SyncGamesToList(); };
            chkFS.CheckedChanged += delegate { Cfg.FamilyShare = chkFS.Checked; UpdateTomlPreview(); };
            chkFS.Checked = Cfg.FamilyShare;
            SetManifestBox();
            string[] argv = Environment.GetCommandLineArgs();
            foreach (string a in argv)
            {
                if (a == "--tab2") tabs.SelectedIndex = 1;
                else if (a == "--tab3") tabs.SelectedIndex = 2;
            }
            RefreshState();
            UpdateTomlPreview();
            if (File.Exists(Path.Combine(SteamDir(), "opensteamtool.toml"))) LoadTomlRaw();
            LoadExtraLua();
            Log("就绪。第一次使用：确认上面的 Steam 目录 → 点「一键装好」。");
        }

        private static Icon LoadIcon()
        {
            try
            {
                Assembly a = Assembly.GetExecutingAssembly();
                using (Stream st = a.GetManifestResourceStream("app.ico"))
                {
                    if (st != null) return new Icon(st);
                }
            }
            catch { }
            return null;
        }

        // ------------------------------------------------------------ 界面搭建
        private void BuildUi()
        {
            LogSink = AppendLog;
            tip = new ToolTip();
            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.Padding = new Point(14, 6);

            TabPage t1 = new TabPage("① 一键装好");
            TabPage t2 = new TabPage("② 同时玩的游戏");
            TabPage t3 = new TabPage("③ 高级 / 日志");
            tabs.TabPages.Add(t1);
            tabs.TabPages.Add(t2);
            tabs.TabPages.Add(t3);
            Controls.Add(tabs);

            // ---------- tab1
            Label l1 = new Label();
            l1.Text = "Steam 目录：";
            l1.Location = new Point(16, 18);
            l1.AutoSize = true;
            t1.Controls.Add(l1);

            txtSteam = new TextBox();
            txtSteam.Location = new Point(98, 15);
            txtSteam.Size = new Size(600, 24);
            txtSteam.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            t1.Controls.Add(txtSteam);

            btnDetect = new Button();
            btnDetect.Text = "自动检测";
            btnDetect.Location = new Point(706, 13);
            btnDetect.Size = new Size(88, 28);
            btnDetect.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnDetect.Click += delegate { txtSteam.Text = DetectSteam(); RefreshState(); };
            t1.Controls.Add(btnDetect);

            btnBrowse = new Button();
            btnBrowse.Text = "浏览…";
            btnBrowse.Location = new Point(800, 13);
            btnBrowse.Size = new Size(88, 28);
            btnBrowse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnBrowse.Click += delegate
            {
                FolderBrowserDialog f = new FolderBrowserDialog();
                f.Description = "选择 Steam 安装目录（里面有 steam.exe）";
                if (f.ShowDialog() == DialogResult.OK) { txtSteam.Text = f.SelectedPath; RefreshState(); }
            };
            t1.Controls.Add(btnBrowse);

            GroupBox gbState = new GroupBox();
            gbState.Text = "当前状态";
            gbState.Location = new Point(16, 50);
            gbState.Size = new Size(872, 150);
            gbState.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            t1.Controls.Add(gbState);

            txtState = new TextBox();
            txtState.Multiline = true;
            txtState.ReadOnly = true;
            txtState.ScrollBars = ScrollBars.Vertical;
            txtState.BorderStyle = BorderStyle.None;
            txtState.BackColor = SystemColors.Window;
            txtState.Font = new Font("Microsoft YaHei UI", 9F);
            txtState.Location = new Point(12, 22);
            txtState.Size = new Size(848, 118);
            txtState.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gbState.Controls.Add(txtState);

            btnInstall = new Button();
            btnInstall.Text = "一键装好 / 修复";
            btnInstall.Location = new Point(16, 212);
            btnInstall.Size = new Size(220, 48);
            btnInstall.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            btnInstall.BackColor = Color.FromArgb(46, 160, 67);
            btnInstall.ForeColor = Color.White;
            btnInstall.FlatStyle = FlatStyle.Flat;
            btnInstall.Click += delegate { DoInstall(); };
            t1.Controls.Add(btnInstall);

            btnRestart = new Button();
            btnRestart.Text = "重启 Steam";
            btnRestart.Location = new Point(248, 212);
            btnRestart.Size = new Size(140, 48);
            btnRestart.Click += delegate { RestartSteam(); };
            t1.Controls.Add(btnRestart);

            btnUninstall = new Button();
            btnUninstall.Text = "卸载并还原";
            btnUninstall.Location = new Point(400, 212);
            btnUninstall.Size = new Size(140, 48);
            btnUninstall.Click += delegate { DoUninstall(); };
            t1.Controls.Add(btnUninstall);

            Label lhint = new Label();
            lhint.Text = "装完必须完全退出 Steam 再打开。";
            lhint.Location = new Point(556, 218);
            lhint.AutoSize = true;
            lhint.ForeColor = Color.DimGray;
            t1.Controls.Add(lhint);

            Label lhint2 = new Label();
            lhint2.Text = "两台电脑都装；谁的库里有这游戏都算数。";
            lhint2.Location = new Point(556, 240);
            lhint2.AutoSize = true;
            lhint2.ForeColor = Color.DimGray;
            t1.Controls.Add(lhint2);

            t1.Controls.Add(SmallBtn("打开备份目录", 16, 268, 120, delegate { OpenPath(Path.Combine(Cfg.DataDir, "backup")); }));
            t1.Controls.Add(SmallBtn("给朋友打包", 144, 268, 110, delegate { MakeFriendPackage(); }));
            t1.Controls.Add(SmallBtn("以 -onlinefix 启动", 262, 268, 150, delegate { LaunchOnlinefix(); }));
            t1.Controls.Add(SmallBtn("检查内核更新", 420, 268, 120, delegate { CheckKernelUpdate(); }));
            t1.Controls.Add(SmallBtn("打开配置目录", 548, 268, 120, delegate { OpenPath(Cfg.DataDir); }));

            Label llog = new Label();
            llog.Text = "操作日志：";
            llog.Location = new Point(16, 306);
            llog.AutoSize = true;
            t1.Controls.Add(llog);

            txtLog = new TextBox();
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BackColor = Color.FromArgb(250, 250, 250);
            txtLog.Font = new Font("Consolas", 9F);
            txtLog.Location = new Point(16, 328);
            txtLog.Size = new Size(872, 268);
            txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            t1.Controls.Add(txtLog);

            // ---------- tab2
            gbAdd = new GroupBox();
            gbAdd.Text = "添加游戏（输入游戏名搜索，或直接贴 Steam 商店链接 / AppID）";
            gbAdd.Location = new Point(14, 12);
            gbAdd.Size = new Size(874, 160);
            gbAdd.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            t2.Controls.Add(gbAdd);

            txtTerm = new TextBox();
            txtTerm.Location = new Point(14, 26);
            txtTerm.Size = new Size(520, 24);
            gbAdd.Controls.Add(txtTerm);

            btnSearch = new Button();
            btnSearch.Text = "搜索";
            btnSearch.Location = new Point(542, 24);
            btnSearch.Size = new Size(80, 28);
            btnSearch.Click += delegate { DoSearch(); };
            gbAdd.Controls.Add(btnSearch);

            btnAddFound = new Button();
            btnAddFound.Text = "添加选中";
            btnAddFound.Location = new Point(628, 24);
            btnAddFound.Size = new Size(100, 28);
            btnAddFound.Click += delegate { AddSelectedFound(); };
            gbAdd.Controls.Add(btnAddFound);

            lstFound = new ListBox();
            lstFound.Location = new Point(14, 58);
            lstFound.Size = new Size(520, 62);
            lstFound.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lstFound.DoubleClick += delegate { AddSelectedFound(); };
            gbAdd.Controls.Add(lstFound);

            txtManual = new TextBox();
            txtManual.Location = new Point(542, 60);
            txtManual.Size = new Size(186, 24);
            txtManual.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gbAdd.Controls.Add(txtManual);

            btnAddManual = new Button();
            btnAddManual.Text = "按 AppID 添加";
            btnAddManual.Location = new Point(734, 58);
            btnAddManual.Size = new Size(126, 28);
            btnAddManual.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnAddManual.Click += delegate { AddManual(); };
            gbAdd.Controls.Add(btnAddManual);

            lvGames = new ListView();
            lvGames.View = View.Details;
            lvGames.FullRowSelect = true;
            lvGames.MultiSelect = true;
            lvGames.GridLines = false;
            lvGames.HideSelection = false;
            lvGames.Location = new Point(14, 182);
            lvGames.Size = new Size(874, 246);
            lvGames.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lvGames.Columns.Add("AppID", 100);
            lvGames.Columns.Add("游戏名称", 560);
            lvGames.Columns.Add("写Lua", 60);
            lvGames.Columns.Add("联机", 60);
            lvGames.DoubleClick += delegate { EditLaunchOptions(); };
            t2.Controls.Add(lvGames);

            btnDelGame = new Button();
            btnDelGame.Text = "删除选中";
            btnDelGame.Location = new Point(14, 438);
            btnDelGame.Size = new Size(96, 30);
            btnDelGame.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnDelGame.Click += delegate { RemoveSelectedGames(); };
            t2.Controls.Add(btnDelGame);

            btnClearGames = new Button();
            btnClearGames.Text = "清空";
            btnClearGames.Location = new Point(116, 438);
            btnClearGames.Size = new Size(70, 30);
            btnClearGames.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnClearGames.Click += delegate
            {
                if (MessageBox.Show("确定清空整个列表？", "确认", MessageBoxButtons.OKCancel) == DialogResult.OK)
                { Cfg.Games.Clear(); SyncGamesToList(); }
            };
            t2.Controls.Add(btnClearGames);

            btnImportLib = new Button();
            btnImportLib.Text = "从我的 Steam 库导入";
            btnImportLib.Location = new Point(192, 438);
            btnImportLib.Size = new Size(164, 30);
            btnImportLib.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnImportLib.Click += delegate { ImportLibrary(); };
            t2.Controls.Add(btnImportLib);

            btnExport = new Button();
            btnExport.Text = "导出清单";
            btnExport.Location = new Point(362, 438);
            btnExport.Size = new Size(96, 30);
            btnExport.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnExport.Click += delegate { ExportList(); };
            t2.Controls.Add(btnExport);

            btnImportCfg = new Button();
            btnImportCfg.Text = "导入清单";
            btnImportCfg.Location = new Point(464, 438);
            btnImportCfg.Size = new Size(96, 30);
            btnImportCfg.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnImportCfg.Click += delegate { ImportList(); };
            t2.Controls.Add(btnImportCfg);

            chkFS = new CheckBox();
            chkFS.Text = "开启「家庭共享同时玩」";
            chkFS.Location = new Point(14, 470);
            chkFS.AutoSize = true;
            chkFS.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            t2.Controls.Add(chkFS);

            chkLua = new CheckBox();
            chkLua.Text = "同时写入 Lua 解锁（没有共享给你的游戏才需要）";
            chkLua.Location = new Point(200, 470);
            chkLua.AutoSize = true;
            chkLua.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            t2.Controls.Add(chkLua);

            btnBatch = new Button();
            btnBatch.Text = "批量粘贴";
            btnBatch.Location = new Point(566, 438);
            btnBatch.Size = new Size(96, 30);
            btnBatch.Click += delegate { DoBatchPaste(); };
            t2.Controls.Add(btnBatch);

            btnNetFix = new Button();
            btnNetFix.Text = "联机修复";
            btnNetFix.Location = new Point(668, 438);
            btnNetFix.Size = new Size(116, 30);
            btnNetFix.Click += delegate { ToggleNetFix(); };
            t2.Controls.Add(btnNetFix);

            chkRealAppid = new CheckBox();
            chkRealAppid.Text = "卡加载 / 黑屏时再加上 -realappid";
            chkRealAppid.Location = new Point(14, 494);
            chkRealAppid.AutoSize = true;
            chkRealAppid.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            t2.Controls.Add(chkRealAppid);

            btnSave = new Button();
            btnSave.Text = "保存并应用";
            btnSave.Location = new Point(702, 470);
            btnSave.Size = new Size(186, 44);
            btnSave.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnSave.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            btnSave.BackColor = Color.FromArgb(0, 120, 212);
            btnSave.ForeColor = Color.White;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.Click += delegate { SaveAndApply(); };
            t2.Controls.Add(btnSave);

            // ---------- tab3
            Label lm = new Label();
            lm.Text = "Manifest 上游：";
            lm.Location = new Point(16, 20);
            lm.AutoSize = true;
            t3.Controls.Add(lm);

            cboManifest = new ComboBox();
            cboManifest.DropDownStyle = ComboBoxStyle.DropDownList;
            cboManifest.Location = new Point(120, 16);
            cboManifest.Size = new Size(260, 24);
            cboManifest.Items.AddRange(new object[] { "20770407（默认）", "wudrm（国内推荐）", "steamrun", "opensteamtool", "manifestdex" });
            cboManifest.SelectedIndexChanged += delegate { UpdateTomlPreview(); };
            t3.Controls.Add(cboManifest);

            btnOpenSteam = new Button();
            btnOpenSteam.Text = "打开 Steam 目录";
            btnOpenSteam.Location = new Point(400, 14);
            btnOpenSteam.Size = new Size(140, 28);
            btnOpenSteam.Click += delegate { OpenPath(SteamDir()); };
            t3.Controls.Add(btnOpenSteam);

            btnOpenLua = new Button();
            btnOpenLua.Text = "打开 Lua 目录";
            btnOpenLua.Location = new Point(548, 14);
            btnOpenLua.Size = new Size(130, 28);
            btnOpenLua.Click += delegate { OpenPath(Path.Combine(SteamDir(), "config", "lua")); };
            t3.Controls.Add(btnOpenLua);

            btnOpenLogs = new Button();
            btnOpenLogs.Text = "打开日志目录";
            btnOpenLogs.Location = new Point(686, 14);
            btnOpenLogs.Size = new Size(130, 28);
            btnOpenLogs.Click += delegate { OpenPath(Path.Combine(SteamDir(), "opensteamtool")); };
            t3.Controls.Add(btnOpenLogs);

            Label lt = new Label();
            lt.Text = "opensteamtool.toml（可以直接改，改完点「保存到 Steam」）：";
            lt.Location = new Point(16, 50);
            lt.AutoSize = true;
            t3.Controls.Add(lt);

            txtToml = new TextBox();
            txtToml.Multiline = true;
            txtToml.ScrollBars = ScrollBars.Both;
            txtToml.WordWrap = false;
            txtToml.AcceptsTab = true;
            txtToml.Font = new Font("Consolas", 9F);
            txtToml.Location = new Point(16, 72);
            txtToml.Size = new Size(872, 196);
            txtToml.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            t3.Controls.Add(txtToml);

            btnSaveToml = new Button();
            btnSaveToml.Text = "保存到 Steam";
            btnSaveToml.Location = new Point(16, 274);
            btnSaveToml.Size = new Size(140, 28);
            btnSaveToml.Click += delegate { SaveTomlRaw(); };
            t3.Controls.Add(btnSaveToml);

            btnLoadToml = new Button();
            btnLoadToml.Text = "从 Steam 重新读取";
            btnLoadToml.Location = new Point(164, 274);
            btnLoadToml.Size = new Size(160, 28);
            btnLoadToml.Click += delegate { LoadTomlRaw(); };
            t3.Controls.Add(btnLoadToml);

            Label lx = new Label();
            lx.Text = "自定义 Lua 片段（addtoken / setManifestid / setAppTicket / setStat 之类）：";
            lx.Location = new Point(16, 310);
            lx.AutoSize = true;
            t3.Controls.Add(lx);

            txtExtra = new TextBox();
            txtExtra.Multiline = true;
            txtExtra.ScrollBars = ScrollBars.Both;
            txtExtra.WordWrap = false;
            txtExtra.Font = new Font("Consolas", 9F);
            txtExtra.Location = new Point(16, 332);
            txtExtra.Size = new Size(872, 72);
            txtExtra.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            t3.Controls.Add(txtExtra);

            btnSaveLua = new Button();
            btnSaveLua.Text = "保存片段";
            btnSaveLua.Location = new Point(16, 410);
            btnSaveLua.Size = new Size(120, 28);
            btnSaveLua.Click += delegate { SaveExtraLua(); };
            t3.Controls.Add(btnSaveLua);

            btnOpenLuaExtra = new Button();
            btnOpenLuaExtra.Text = "打开 Lua 目录";
            btnOpenLuaExtra.Location = new Point(144, 410);
            btnOpenLuaExtra.Size = new Size(130, 28);
            btnOpenLuaExtra.Click += delegate { OpenPath(Path.Combine(SteamDir(), "config", "lua")); };
            t3.Controls.Add(btnOpenLuaExtra);

            btnRefreshLog = new Button();
            btnRefreshLog.Text = "刷新运行日志";
            btnRefreshLog.Location = new Point(282, 410);
            btnRefreshLog.Size = new Size(130, 28);
            btnRefreshLog.Click += delegate { RefreshRunlog(); };
            t3.Controls.Add(btnRefreshLog);

            Label lb = new Label();
            lb.Text = "内置 OpenSteamTool 1.6.0（huanyuejue 版）· 改坏了点「卸载并还原」就好";
            lb.Location = new Point(430, 416);
            lb.AutoSize = true;
            lb.ForeColor = Color.DimGray;
            t3.Controls.Add(lb);

            Label ldrop = new Label();
            ldrop.Text = "小技巧：快捷方式/商店链接/游戏目录可直接拖进来添加；双击列表某一行可以改它的启动选项（-dx11、-novid 之类）";
            ldrop.Location = new Point(14, 130);
            ldrop.AutoSize = true;
            ldrop.ForeColor = Color.FromArgb(0, 120, 212);
            gbAdd.Controls.Add(ldrop);

            txtRunlog = new TextBox();
            txtRunlog.Multiline = true;
            txtRunlog.ReadOnly = true;
            txtRunlog.ScrollBars = ScrollBars.Both;
            txtRunlog.WordWrap = false;
            txtRunlog.Font = new Font("Consolas", 8.5F);
            txtRunlog.Location = new Point(16, 446);
            txtRunlog.Size = new Size(872, 148);
            txtRunlog.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            t3.Controls.Add(txtRunlog);

            Load += delegate { FixLayout(); };

            WireDrop(this);
            WireDrop(t1);
            WireDrop(t2);
            WireDrop(t3);
            WireDrop(lvGames);
            WireDrop(lstFound);
        }


        // TabPage 在 BuildUi 时还没有最终高度，锚定控件会被拉歪；等窗体 Load 完再钉一次坐标
        private void FixLayout()
        {
            gbAdd.SetBounds(14, 12, 874, 160);
            txtTerm.SetBounds(14, 26, 520, 24);
            btnSearch.SetBounds(542, 24, 80, 28);
            btnAddFound.SetBounds(628, 24, 100, 28);
            lstFound.SetBounds(14, 58, 520, 62);
            txtManual.SetBounds(542, 60, 186, 24);
            btnAddManual.SetBounds(734, 58, 126, 28);
            lvGames.SetBounds(14, 182, 874, 246);
            btnDelGame.SetBounds(14, 438, 96, 30);
            btnClearGames.SetBounds(116, 438, 70, 30);
            btnImportLib.SetBounds(192, 438, 164, 30);
            btnExport.SetBounds(362, 438, 96, 30);
            btnImportCfg.SetBounds(464, 438, 96, 30);
            chkFS.Location = new Point(14, 470);
            chkLua.Location = new Point(200, 470);
            chkRealAppid.Location = new Point(14, 494);
            btnSave.SetBounds(702, 470, 186, 44);
            btnBatch.SetBounds(566, 438, 96, 30);
            btnNetFix.SetBounds(668, 438, 116, 30);
            txtLog.SetBounds(16, 328, 872, 268);
            txtToml.SetBounds(16, 72, 872, 196);
            btnSaveToml.SetBounds(16, 274, 140, 28);
            btnLoadToml.SetBounds(164, 274, 160, 28);
            txtExtra.SetBounds(16, 332, 872, 72);
            btnSaveLua.SetBounds(16, 410, 120, 28);
            btnOpenLuaExtra.SetBounds(144, 410, 130, 28);
            btnRefreshLog.SetBounds(282, 410, 130, 28);
            txtRunlog.SetBounds(16, 446, 872, 148);
        }

        // ------------------------------------------------------------ 基础工具
        private string SteamDir()
        {
            return txtSteam.Text.Trim().TrimEnd('\\', '/');
        }

        internal static Action<string> LogSink;

        internal static void Log(string msg)
        {
            if (LogSink != null) LogSink(msg);
        }

        private void AppendLog(string msg)
        {
            txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + "\r\n");
        }

        private void OpenPath(string p)
        {
            try
            {
                if (!Directory.Exists(p)) Directory.CreateDirectory(p);
                Process.Start("explorer.exe", "\"" + p + "\"");
            }
            catch (Exception ex) { Log("打开目录失败：" + ex.Message); }
        }

        private static string TrimSlash(string p)
        {
            if (p == null) return "";
            return p.Trim().TrimEnd('\\', '/');
        }

        internal static string DetectSteam()
        {
            List<string> cand = new List<string>();
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Valve\\Steam"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("SteamPath");
                        if (v != null) cand.Add(TrimSlash(v.ToString()));
                        object e = k.GetValue("SteamExe");
                        if (e != null)
                        {
                            string exe = e.ToString().Replace('/', '\\');
                            int idx = exe.LastIndexOf('\\');
                            if (idx > 0) cand.Add(TrimSlash(exe.Substring(0, idx)));
                        }
                    }
                }
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey("SOFTWARE\\WOW6432Node\\Valve\\Steam"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("InstallPath");
                        if (v != null) cand.Add(TrimSlash(v.ToString()));
                    }
                }
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Valve\\Steam"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("InstallPath");
                        if (v != null) cand.Add(TrimSlash(v.ToString()));
                    }
                }
            }
            catch { }
            cand.Add("C:\\Program Files (x86)\\Steam");
            cand.Add("C:\\Program Files\\Steam");
            cand.Add("D:\\Steam");
            cand.Add("D:\\Program Files (x86)\\Steam");
            cand.Add("E:\\Steam");
            foreach (string c in cand)
                if (c.Length > 0 && File.Exists(Path.Combine(NormPath(c), "steam.exe"))) return NormPath(c);
            return cand.Count > 0 ? NormPath(cand[0]) : "";
        }

        internal static string NormPath(string p)
        {
            if (p == null) return "";
            string r = p.Trim().Replace('/', '\\');
            return r.TrimEnd('\\');
        }

        internal static byte[] ReadShared(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete))
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[65536];
                int n;
                while ((n = fs.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                return ms.ToArray();
            }
        }

        internal static string OursMd5(string name)
        {
            try
            {
                string f = Path.Combine(Cfg.DataDir, "ours.txt");
                if (!File.Exists(f)) return null;
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0 && line.Substring(0, eq).Trim().ToLowerInvariant() == name.ToLowerInvariant())
                        return line.Substring(eq + 1).Trim();
                }
            }
            catch { }
            return null;
        }

        internal static void OursRecord(string name, string md5)
        {
            try
            {
                Directory.CreateDirectory(Cfg.DataDir);
                string f = Path.Combine(Cfg.DataDir, "ours.txt");
                List<string> lines = new List<string>();
                if (File.Exists(f))
                {
                    foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                    {
                        int eq = line.IndexOf('=');
                        if (eq > 0 && line.Substring(0, eq).Trim().ToLowerInvariant() == name.ToLowerInvariant()) continue;
                        if (line.Trim().Length > 0) lines.Add(line);
                    }
                }
                lines.Add(name + "=" + md5);
                StringBuilder nb = new StringBuilder();
                foreach (string l in lines) nb.AppendLine(l);
                File.WriteAllText(f, nb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private static byte[] Res(string name)
        {
            Assembly a = Assembly.GetExecutingAssembly();
            using (Stream st = a.GetManifestResourceStream(name))
            {
                if (st == null) throw new Exception("内置文件缺失：" + name);
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[65536];
                    int n;
                    while ((n = st.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                    return ms.ToArray();
                }
            }
        }

        private static string Md5(byte[] data)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] h = md5.ComputeHash(data);
                StringBuilder sb = new StringBuilder();
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        private static bool SteamRunning()
        {
            try { return Process.GetProcessesByName("steam").Length > 0; }
            catch { return false; }
        }

        // ------------------------------------------------------------ 状态显示
        private void RefreshState()
        {
            string steam = SteamDir();
            StringBuilder sb = new StringBuilder();
            bool ok = File.Exists(Path.Combine(steam, "steam.exe"));
            if (ok) sb.AppendLine("Steam 目录：正常  " + steam);
            else sb.AppendLine("Steam 目录：没找到 steam.exe，请点「自动检测」或「浏览」重新选一次");

            if (ok)
            {
                int have = 0;
                foreach (string n in PayloadNames)
                    if (File.Exists(Path.Combine(steam, n))) have++;
                sb.AppendLine("注入文件：已安装 " + have + "/3" + (have == 3 ? "  ✔" : "  （点「一键装好」补上）"));

                string toml = Path.Combine(steam, "opensteamtool.toml");
                if (File.Exists(toml))
                {
                    string fs = ReadFamilyShareState(toml);
                    sb.AppendLine("配置文件：已就位  opensteamtool.toml   " + fs);
                }
                else sb.AppendLine("配置文件：还没有，点「一键装好」会生成");

                string lua = Path.Combine(steam, "config", "lua", "ostool.lua");
                sb.AppendLine("Lua 解锁：" + (File.Exists(lua) ? "已写入 ostool.lua" : "未写入（只用同时玩就不需要）"));

                int pats = 0;
                try
                {
                    string pat = Path.Combine(steam, "opensteamtool", "pattern");
                    if (Directory.Exists(pat)) pats = Directory.GetFiles(pat, "*.toml", SearchOption.AllDirectories).Length;
                }
                catch { }
                sb.AppendLine("Steam 版本签名：" + (pats > 0
                    ? "已缓存 " + pats + " 个 ✔（Steam 更新后会自动重新获取）"
                    : "还没有（第一次启动 Steam 时会联网自动获取）"));
                sb.AppendLine("列表里的游戏：" + Cfg.Games.Count + " 个    Steam 进程：" + (SteamRunning() ? "正在运行" : "未运行"));
            }
            txtState.Text = sb.ToString();
        }

        internal static string ReadFamilyShareState(string toml)
        {
            try
            {
                TomlDoc doc = TomlDoc.Parse(File.ReadAllText(toml, Encoding.UTF8));
                if (!doc.Body.ContainsKey("family_share")) return "[family_share] 缺失";
                foreach (string l in doc.Body["family_share"])
                {
                    string t = l.Trim();
                    if (t.StartsWith("enabled"))
                        return t.Replace(" ", "").ToLowerInvariant().EndsWith("true") ? "[family_share] 已开启 ✔" : "[family_share] 关闭中";
                }
                return "[family_share] 未设置";
            }
            catch { return ""; }
        }

        // ------------------------------------------------------------ 安装
        private void DoInstall()
        {
            string steam = SteamDir();
            if (!File.Exists(Path.Combine(steam, "steam.exe")))
            {
                MessageBox.Show("这个目录里没有 steam.exe，先选对 Steam 目录。", "路径不对", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            bool closed = false;
            if (SteamRunning())
            {
                if (MessageBox.Show("Steam 正在运行，文件被它占着没法写。\r\n现在帮你关掉 Steam，装完再自动打开？",
                        "先关掉 Steam", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    MessageBox.Show("那请先完全退出 Steam（右下角托盘图标右键 → 退出），再点一次「一键装好」。", "提示");
                    return;
                }
                Log("正在关闭 Steam…");
                ShutdownSteam(steam);
                closed = true;
            }
            try
            {
                InstallTo(steam);
                RefreshState();
                LoadTomlRaw();
                MessageBox.Show("装好了 ✔\r\n\r\n接下来：\r\n1. 打开 Steam（刚才帮你关掉了，会自动帮你开）\r\n2. 到「② 同时玩的游戏」把要一起玩的游戏加进去，点「保存并应用」\r\n\r\n朋友那台电脑也要装同一个程序并加同一个游戏。",
                    "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                if (closed && !SteamRunning()) RestartSteam();
            }
            catch (Exception ex)
            {
                Log("安装失败：" + ex.Message);
                MessageBox.Show("安装失败：\r\n" + ex.Message + "\r\n\r\n如果提示文件被占用，请先完全退出 Steam（任务栏右键退出）。",
                    "失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        internal static void InstallTo(string steam)
        {
            {
                Cfg.SteamDir = steam;
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string bdir = Path.Combine(Cfg.DataDir, "backup", stamp);
                int backed = 0;
                int skipped = 0;
                foreach (string name in PayloadNames)
                {
                    byte[] data = Res(name);
                    string target = Path.Combine(steam, name);
                    string hNew = Md5(data);
                    string hCur = null;
                    if (File.Exists(target))
                    {
                        try { hCur = Md5(ReadShared(target)); }
                        catch { hCur = null; }
                    }
                    if (hCur != null && hCur == hNew)
                    {
                        skipped++;
                        Log(name + " 已是最新，跳过");
                        continue;
                    }
                    if (hCur != null && OursMd5(name) != hCur)
                    {
                        Directory.CreateDirectory(bdir);
                        File.Copy(target, Path.Combine(bdir, name), true);
                        backed++;
                        Log("备份了原有的 " + name);
                    }
                    try
                    {
                        File.WriteAllBytes(target, data);
                    }
                    catch (Exception ex)
                    {
                        throw new IOException("写入 " + name + " 失败：它正被 Steam 使用。\r\n"
                            + "请先在托盘图标上右键 → 退出 Steam，完全退出后再点一次。", ex);
                    }
                    OursRecord(name, hNew);
                    Log("已放入 " + name + "（" + data.Length + " 字节）");
                }
                if (skipped == PayloadNames.Length) Log("三个文件都已经是最新的，无需改动");
                if (backed > 0) Log("原始文件备份在：" + bdir);

                Directory.CreateDirectory(Path.Combine(steam, "config", "lua"));
                WriteToml(steam);
                WriteLua(steam);
                Cfg.Save();
                Log("配置完成。请完全退出 Steam 再重新打开。");
            }
        }

        internal static void BackupToml(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                string bak = path + ".ostool.bak";
                File.Copy(path, bak, true);
            }
            catch { }
        }

        internal static void WriteToml(string steam)
        {
            string path = Path.Combine(steam, "opensteamtool.toml");
            BackupToml(path);
            string text;
            if (File.Exists(path)) text = File.ReadAllText(path, Encoding.UTF8);
            else text = DefaultToml();

            TomlDoc doc = TomlDoc.Parse(text);
            doc.SetKey("manifest", "url", "\"" + Cfg.ManifestUrl + "\"");
            doc.SetKey("manifest", "failover", "true");
            doc.SetKey("stats", "enable_api", "true");
            if (!doc.Body.ContainsKey("log")) doc.SetKey("log", "level", "\"info\"");
            doc.SetKey("family_share", "enabled", Cfg.FamilyShare ? "true" : "false");
            long[] ids = GameIds();
            if (ids.Length == 0)
            {
                List<string> sec = doc.Sec("family_share");
                for (int k = sec.Count - 1; k >= 0; k--)
                    if (sec[k].Trim().StartsWith("appids")) sec.RemoveAt(k);
                sec.Add("# appids = []   （列表为空 = 关闭）");
            }
            else
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("[");
                for (int k = 0; k < ids.Length; k++)
                {
                    if (k > 0) sb.Append(", ");
                    sb.Append(ids[k]);
                }
                sb.Append("]");
                doc.SetKey("family_share", "appids", sb.ToString());
            }
            File.WriteAllText(path, doc.Render(), new UTF8Encoding(false));
            Log("已写入 opensteamtool.toml（" + (Cfg.FamilyShare ? "同时玩已开启" : "同时玩已关闭") + "，" + ids.Length + " 个 AppID）");
        }

        private static string DefaultToml()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 由 OSTool 生成 —— Steam 运行中改这个文件会自动热重载");
            sb.AppendLine();
            sb.AppendLine("[log]");
            sb.AppendLine("level = \"info\"");
            sb.AppendLine();
            sb.AppendLine("[manifest]");
            sb.AppendLine("url = \"20770407\"");
            sb.AppendLine("failover = true");
            sb.AppendLine("timeout_resolve_ms = 5000");
            sb.AppendLine("timeout_connect_ms = 5000");
            sb.AppendLine("timeout_send_ms = 10000");
            sb.AppendLine("timeout_recv_ms = 10000");
            sb.AppendLine();
            sb.AppendLine("[stats]");
            sb.AppendLine("enable_api = true");
            sb.AppendLine();
            sb.AppendLine("[presence]");
            sb.AppendLine("display = \"spacewar\"");
            sb.AppendLine();
            sb.AppendLine("[family_share]");
            sb.AppendLine("enabled = false");
            return sb.ToString();
        }

        internal static void WriteLua(string steam)
        {
            string dir = Path.Combine(steam, "config", "lua");
            string path = Path.Combine(dir, "ostool.lua");
            if (!Cfg.WriteLua)
            {
                if (File.Exists(path)) { File.Delete(path); Log("已移除 ostool.lua（不再写 Lua 解锁）"); }
                return;
            }
            Directory.CreateDirectory(dir);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("-- OSTool 自动生成，改这里会被下次「保存并应用」覆盖");
            sb.AppendLine("-- 需要访问令牌/固定版本的游戏，请另建一个 lua 文件写 addtoken / setManifestid");
            foreach (Game g in Cfg.Games)
                sb.AppendLine("addappid(" + g.Id + ")");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Log("已写入 " + path + "（" + Cfg.Games.Count + " 条 addappid）");
        }

        internal static long[] GameIds()
        {
            List<long> ids = new List<long>();
            foreach (Game g in Cfg.Games) if (!ids.Contains(g.Id)) ids.Add(g.Id);
            return ids.ToArray();
        }

        // ------------------------------------------------------------ 卸载
        private void DoUninstall()
        {
            string steam = SteamDir();
            if (MessageBox.Show("会删掉注入文件、还原安装前的原始文件、关掉同时玩。\r\n继续？", "卸载",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            try
            {
                UninstallFrom(steam);
                RefreshState();
                LoadTomlRaw();
                bool askStart = MessageBox.Show("卸载完成。\r\n\r\n现在帮你打开 Steam？", "完成",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes;
                if (askStart) RestartSteam();
            }
            catch (Exception ex)
            {
                Log("卸载失败：" + ex.Message);
                MessageBox.Show("卸载失败：" + ex.Message, "失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        internal static void UninstallFrom(string steam)
        {
            {
                if (SteamRunning())
                {
                    Log("Steam 正在运行，先关掉它…");
                    ShutdownSteam(steam);
                }
                foreach (string name in PayloadNames)
                {
                    string t = Path.Combine(steam, name);
                    if (File.Exists(t)) { File.Delete(t); Log("已删除 " + name); }
                }
                string bdir = LatestBackup();
                if (bdir != null)
                {
                    foreach (string f in Directory.GetFiles(bdir))
                    {
                        string dst = Path.Combine(steam, Path.GetFileName(f));
                        File.Copy(f, dst, true);
                        Log("已还原 " + Path.GetFileName(f));
                    }
                    Log("还原来源：" + bdir);
                }
                string lua = Path.Combine(steam, "config", "lua", "ostool.lua");
                if (File.Exists(lua)) { File.Delete(lua); Log("已删除 ostool.lua"); }
                string toml = Path.Combine(steam, "opensteamtool.toml");
                if (File.Exists(toml))
                {
                    TomlDoc doc = TomlDoc.Parse(File.ReadAllText(toml, Encoding.UTF8));
                    doc.SetKey("family_share", "enabled", "false");
                    File.WriteAllText(toml, doc.Render(), new UTF8Encoding(false));
                    Log("已关闭 opensteamtool.toml 里的同时玩");
                }
            }
        }

        private static string LatestBackup()
        {
            try
            {
                string root = Path.Combine(Cfg.DataDir, "backup");
                if (!Directory.Exists(root)) return null;
                string[] dirs = Directory.GetDirectories(root);
                if (dirs.Length == 0) return null;
                Array.Sort(dirs);
                return dirs[dirs.Length - 1];
            }
            catch { return null; }
        }

        // ------------------------------------------------------------ Steam 开关
        internal static void ShutdownSteam(string steam)
        {
            try
            {
                string exe = Path.Combine(steam, "steam.exe");
                if (File.Exists(exe))
                {
                    ProcessStartInfo psi = new ProcessStartInfo(exe, "-shutdown");
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
                for (int k = 0; k < 24; k++)
                {
                    Thread.Sleep(500);
                    if (!SteamRunning()) break;
                }
                if (SteamRunning())
                {
                    foreach (Process p in Process.GetProcessesByName("steam"))
                    {
                        try { p.Kill(); } catch { }
                    }
                    Thread.Sleep(1500);
                }
            }
            catch (Exception ex) { Log("关闭 Steam 出错：" + ex.Message); }
        }

        private void RestartSteam()
        {
            string exe = Path.Combine(SteamDir(), "steam.exe");
            if (!File.Exists(exe)) { MessageBox.Show("找不到 steam.exe，先选对目录。", "提示"); return; }
            Log("正在关闭 Steam…");
            ShutdownSteam(SteamDir());
            Log("正在启动 Steam…");
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe);
                psi.WorkingDirectory = SteamDir();
                psi.UseShellExecute = true;
                Process.Start(psi);
                Log("Steam 已启动。");
            }
            catch (Exception ex) { Log("启动失败：" + ex.Message); }
            RefreshState();
        }

        // ------------------------------------------------------------ 游戏列表
        private void SyncGamesToList()
        {
            lvGames.BeginUpdate();
            lvGames.Items.Clear();
            Dictionary<long, string> net = ReadNetFlags(SteamDir());
            foreach (Game g in Cfg.Games)
            {
                ListViewItem it = new ListViewItem(g.Id.ToString());
                it.SubItems.Add(g.Name == null ? "" : g.Name);
                it.SubItems.Add(Cfg.WriteLua ? "是" : "否");
                it.SubItems.Add(net.ContainsKey(g.Id) ? "开" : "关");
                lvGames.Items.Add(it);
            }
            lvGames.EndUpdate();
        }

        private void AddGame(long id, string name)
        {
            foreach (Game g in Cfg.Games)
                if (g.Id == id)
                {
                    Log("已经在列表里了：" + id);
                    return;
                }
            Cfg.Games.Add(new Game(id, name));
            Cfg.Games.Sort(delegate(Game a, Game b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            SyncGamesToList();
            Log("已添加：" + name + " (" + id + ")  记得点「保存并应用」");
        }

        private static long ParseAppId(string text)
        {
            if (text == null) return 0;
            string t = text.Trim();
            Match m = Regex.Match(t, @"(?:store\.steampowered\.com/app/|steamcommunity\.com/app/)(\d+)");
            if (m.Success) return long.Parse(m.Groups[1].Value);
            Match m2 = Regex.Match(t, @"^\s*(\d{2,9})\s*$");
            if (m2.Success) return long.Parse(m2.Groups[1].Value);
            Match m3 = Regex.Match(t, @"(\d{3,9})");
            if (m3.Success) return long.Parse(m3.Groups[1].Value);
            return 0;
        }

        private void AddManual()
        {
            long id = ParseAppId(txtManual.Text);
            if (id <= 0) { MessageBox.Show("没识别出 AppID。可以直接贴商店链接，或输入数字 AppID。", "提示"); return; }
            AddGame(id, "AppID " + id);
            txtManual.Text = "";
        }

        private void AddSelectedFound()
        {
            if (lstFound.SelectedItem == null) { Log("先在搜索结果里点一个游戏"); return; }
            FindItem it = lstFound.SelectedItem as FindItem;
            if (it == null) return;
            AddGame(it.Id, it.Name);
        }

        private void RemoveSelectedGames()
        {
            if (lvGames.SelectedItems.Count == 0) { Log("先选中要删的行"); return; }
            List<long> ids = new List<long>();
            foreach (ListViewItem it in lvGames.SelectedItems)
            {
                long id;
                if (long.TryParse(it.Text, out id)) ids.Add(id);
            }
            for (int k = Cfg.Games.Count - 1; k >= 0; k--)
                if (ids.Contains(Cfg.Games[k].Id)) Cfg.Games.RemoveAt(k);
            SyncGamesToList();
            Log("已删除 " + ids.Count + " 个");
        }

        // ------------------------------------------------------------ 联机修复 (-onlinefix)
        internal static List<string> LocalConfigs(string steam)
        {
            List<string> list = new List<string>();
            try
            {
                string ud = Path.Combine(steam, "userdata");
                if (Directory.Exists(ud))
                    foreach (string d in Directory.GetDirectories(ud))
                    {
                        string f = Path.Combine(d, "config", "localconfig.vdf");
                        if (File.Exists(f)) list.Add(f);
                    }
            }
            catch { }
            return list;
        }

        // 返回 appid -> LaunchOptions（只含带 -onlinefix 的）
        internal static Dictionary<long, string> ReadNetFlags(string steam)
        {
            Dictionary<long, string> d = new Dictionary<long, string>();
            if (steam == null || steam.Length == 0) return d;
            foreach (string f in LocalConfigs(steam))
            {
                try
                {
                    string t = File.ReadAllText(f, Encoding.UTF8);
                    KvNode apps = Vdf.Apps(t);
                    if (apps == null) continue;
                    foreach (KvNode c in apps.Children)
                    {
                        long id;
                        if (!long.TryParse(c.Key, out id)) continue;
                        string lo = Vdf.GetLaunch(apps, id);
                        if (lo.IndexOf("-onlinefix", StringComparison.OrdinalIgnoreCase) >= 0 && !d.ContainsKey(id))
                            d[id] = lo;
                    }
                }
                catch { }
            }
            return d;
        }

        internal static string ToggleTokens(string cur, string token, bool on)
        {
            List<string> parts = new List<string>();
            foreach (string p in (cur == null ? "" : cur).Split(' '))
                if (p.Trim().Length > 0) parts.Add(p.Trim());
            bool has = false;
            for (int i = parts.Count - 1; i >= 0; i--)
                if (string.Equals(parts[i], token, StringComparison.OrdinalIgnoreCase))
                {
                    has = true;
                    if (!on) parts.RemoveAt(i);
                }
            if (on && !has) parts.Add(token);
            return string.Join(" ", parts.ToArray());
        }

        internal static void SetNetFix(string steam, List<long> ids, bool on, bool realAppId)
        {
            foreach (string f in LocalConfigs(steam))
            {
                try
                {
                    string t = File.ReadAllText(f, Encoding.UTF8);
                    bool changed = false;
                    foreach (long id in ids)
                    {
                        KvNode apps = Vdf.Apps(t);
                        string cur = Vdf.GetLaunch(apps, id);
                        string nv = ToggleTokens(cur, "-onlinefix", on);
                        nv = ToggleTokens(nv, "-realappid", on && realAppId);
                        nv = nv.Trim();
                        if (nv == cur.Trim()) continue;
                        string nt = Vdf.SetLaunch(t, id, nv);
                        if (nt != null) { t = nt; changed = true; }
                    }
                    if (changed)
                    {
                        File.Copy(f, f + ".ostool.bak", true);
                        File.WriteAllText(f, t, new UTF8Encoding(false));
                        Log("已写入启动选项：" + f);
                    }
                }
                catch (Exception ex) { Log("写 " + f + " 失败：" + ex.Message); }
            }
        }

        private void ToggleNetFix()
        {
            if (lvGames.SelectedItems.Count == 0)
            {
                MessageBox.Show("先在列表里选中要操作的游戏（可以多选）。\r\n\r\n"
                    + "「联机修复」= 给这些游戏在 Steam 的启动选项里加上 -onlinefix：\r\n"
                    + "让需要 Steam 大厅匹配的游戏以 480(Spacewar) 身份上线，两台电脑就能联机。", "联机修复");
                return;
            }
            List<long> ids = new List<long>();
            foreach (ListViewItem it in lvGames.SelectedItems)
            {
                long id;
                if (long.TryParse(it.Text, out id)) ids.Add(id);
            }
            string steam = SteamDir();
            Dictionary<long, string> cur = ReadNetFlags(steam);
            int onCount = 0;
            foreach (long id in ids) if (cur.ContainsKey(id)) onCount++;
            bool turnOn = onCount == 0;

            string msg = turnOn
                ? "给选中的 " + ids.Count + " 个游戏打开「联机修复」？\r\n\r\n"
                  + "【先看这里】大多数游戏不用开：不开的时候你的游戏身份就是它自己的 appid，"
                  + "  正版好友在大厅里直接能看到、能加入，他什么都不用装。\r\n\r\n"
                  + "只有遇到这几种情况才需要开：大厅列表找不到房间 / 加入失败 / 提示没有授权 / 只能邀请进不去。\r\n\r\n"
                  + "开了以后：游戏会伪装成 480(Spacewar) 上线，"
                  + "  要联机的人两边都得开，同一时间只能跑一个这种游戏。\r\n"
                  + "要是不开也能联上，就别开。"
                : "把选中的游戏关掉「联机修复」？（去掉 -onlinefix，改回真 appid）";
            if (MessageBox.Show(msg, "联机修复", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;

            bool closed = false;
            if (SteamRunning())
            {
                Log("正在关闭 Steam…");
                ShutdownSteam(steam);
                closed = true;
            }
            SetNetFix(steam, ids, turnOn, chkRealAppid.Checked);
            SyncGamesToList();
            Log(turnOn ? ("已给 " + ids.Count + " 个游戏打开联机修复") : ("已给 " + ids.Count + " 个游戏关掉联机修复"));
            if (closed)
            {
                if (MessageBox.Show("改好了，现在打开 Steam？", "完成", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    RestartSteam();
            }
            else MessageBox.Show("改好了。重启一次 Steam 生效。", "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ------------------------------------------------------------ 启动选项（localconfig.vdf LaunchOptions）
        private void EditLaunchOptions()
        {
            if (lvGames.SelectedItems.Count != 1)
            {
                Log("双击列表里的某一行（一次一个游戏）来改它的启动选项");
                return;
            }
            long appid;
            if (!long.TryParse(lvGames.SelectedItems[0].Text, out appid)) return;
            string steam = SteamDir();
            if (!File.Exists(Path.Combine(steam, "steam.exe"))) { MessageBox.Show("先选对 Steam 目录。", "提示"); return; }

            string cur = "";
            foreach (string f in LocalConfigs(steam))
            {
                try
                {
                    string t = File.ReadAllText(f, Encoding.UTF8);
                    string v = Vdf.GetLaunch(Vdf.Apps(t), appid);
                    if (v.Length > 0) { cur = v; break; }
                }
                catch { }
            }

            using (LaunchOptForm dlg = new LaunchOptForm(appid, cur))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (SteamRunning())
                {
                    if (MessageBox.Show("改启动选项要 Steam 先退出（否则退出时会被它写回去）。\r\n现在帮你关掉，改完再打开？",
                            "先关掉 Steam", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    ShutdownSteam(steam);
                }
                List<long> one = new List<long>();
                one.Add(appid);
                SetLaunchRaw(steam, appid, dlg.Result);
                SyncGamesToList();
                Log("已设置 " + appid + " 的启动选项：" + (dlg.Result.Length == 0 ? "(清空)" : dlg.Result));
                if (!SteamRunning())
                    if (MessageBox.Show("改好了，现在打开 Steam？", "完成", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                        RestartSteam();
            }
        }

        internal static void SetLaunchRaw(string steam, long appid, string value)
        {
            foreach (string f in LocalConfigs(steam))
            {
                try
                {
                    string t = File.ReadAllText(f, Encoding.UTF8);
                    string cur = Vdf.GetLaunch(Vdf.Apps(t), appid);
                    if (cur.Trim() == value.Trim()) continue;
                    string nt = Vdf.SetLaunch(t, appid, value.Trim());
                    if (nt == null) continue;
                    File.Copy(f, f + ".ostool.bak", true);
                    File.WriteAllText(f, nt, new UTF8Encoding(false));
                    Log("已写入启动选项：" + f);
                }
                catch (Exception ex) { Log("写 " + f + " 失败：" + ex.Message); }
            }
        }

        // ------------------------------------------------------------ 保存
        private void SaveAndApply()
        {
            string steam = SteamDir();
            Cfg.SteamDir = steam;
            Cfg.WriteLua = chkLua.Checked;
            Cfg.FamilyShare = chkFS.Checked;
            Cfg.ManifestUrl = ManifestValue();
            Cfg.Save();
            bool ready = File.Exists(Path.Combine(steam, "steam.exe"));
            if (ready)
            {
                try
                {
                    WriteToml(steam);
                    WriteLua(steam);
                }
                catch (Exception ex)
                {
                    Log("写入失败：" + ex.Message);
                    MessageBox.Show("写入失败：" + ex.Message, "失败");
                    return;
                }
            }
            else Log("Steam 目录不对，只保存了列表，没有写文件");
            SyncGamesToList();
            RefreshState();
            if (ready) LoadTomlRaw(); else UpdateTomlPreview();
            if (MessageBox.Show("已保存 ✔\r\n\r\n现在重启 Steam 让它生效？（推荐）\r\n\r\n"
                    + "同一时间只能跑一个「联机修复」的游戏；要联机的两个人两边都得开。", "保存成功",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                RestartSteam();
            else if (Cfg.FamilyShare)
                MessageBox.Show("如果好友说看不到你在玩这款游戏、游戏时长也不涨 —— 这是「同时玩」的取舍，不是坏了。\r\n\r\n点「联机修复」可以让需要大厅匹配的游戏以 Spacewar 身份联机。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private string ManifestValue()
        {
            switch (cboManifest.SelectedIndex)
            {
                case 1: return "wudrm";
                case 2: return "steamrun";
                case 3: return "opensteamtool";
                case 4: return "manifestdex";
                default: return "20770407";
            }
        }

        private void SetManifestBox()
        {
            int idx = 0;
            if (Cfg.ManifestUrl == "wudrm") idx = 1;
            else if (Cfg.ManifestUrl == "steamrun") idx = 2;
            else if (Cfg.ManifestUrl == "opensteamtool") idx = 3;
            else if (Cfg.ManifestUrl == "manifestdex") idx = 4;
            cboManifest.SelectedIndex = idx;
        }

        private void UpdateTomlPreview()
        {
            try
            {
                string baseText = txtToml.Text.Trim().Length > 0 ? txtToml.Text : DefaultToml();
                TomlDoc doc = TomlDoc.Parse(baseText);
                doc.SetKey("manifest", "url", "\"" + ManifestValue() + "\"");
                doc.SetKey("family_share", "enabled", chkFS.Checked ? "true" : "false");
                long[] ids = GameIds();
                if (ids.Length > 0)
                {
                    StringBuilder sb = new StringBuilder("[");
                    for (int k = 0; k < ids.Length; k++)
                    {
                        if (k > 0) sb.Append(", ");
                        sb.Append(ids[k]);
                    }
                    sb.Append("]");
                    doc.SetKey("family_share", "appids", sb.ToString());
                }
                txtToml.Text = doc.Render().Replace("\n", "\r\n");
            }
            catch { }
        }

        private void LoadExtraLua()
        {
            try
            {
                string p = Path.Combine(SteamDir(), "config", "lua", "ostool_extra.lua");
                if (File.Exists(p))
                    txtExtra.Text = File.ReadAllText(p, Encoding.UTF8).Replace("\r\n", "\n").Replace("\n", "\r\n");
            }
            catch { }
        }

        private void LoadTomlRaw()
        {
            string p = Path.Combine(SteamDir(), "opensteamtool.toml");
            if (File.Exists(p))
            {
                txtToml.Text = File.ReadAllText(p, Encoding.UTF8).Replace("\r\n", "\n").Replace("\n", "\r\n");
                Log("已从 Steam 目录读取 opensteamtool.toml");
            }
            else Log("还没有 opensteamtool.toml，先点「一键装好」");
        }

        private void SaveTomlRaw()
        {
            string steam = SteamDir();
            if (!File.Exists(Path.Combine(steam, "steam.exe"))) { MessageBox.Show("先选对 Steam 目录。", "提示"); return; }
            try
            {
                string p = Path.Combine(steam, "opensteamtool.toml");
                BackupToml(p);
                File.WriteAllText(p, txtToml.Text.Replace("\r\n", "\n"), new UTF8Encoding(false));
                Log("已保存 opensteamtool.toml（Steam 开着的话会自动热重载）");
                RefreshState();
            }
            catch (Exception ex)
            {
                Log("保存失败：" + ex.Message);
                MessageBox.Show("保存失败：" + ex.Message, "失败");
            }
        }

        private void SaveExtraLua()
        {
            string steam = SteamDir();
            if (!File.Exists(Path.Combine(steam, "steam.exe"))) { MessageBox.Show("先选对 Steam 目录。", "提示"); return; }
            try
            {
                string dir = Path.Combine(steam, "config", "lua");
                string p = Path.Combine(dir, "ostool_extra.lua");
                if (txtExtra.Text.Trim().Length == 0)
                {
                    if (File.Exists(p)) { File.Delete(p); Log("已删除 ostool_extra.lua"); }
                    else Log("片段是空的，没有写文件");
                    return;
                }
                Directory.CreateDirectory(dir);
                File.WriteAllText(p, "-- OSTool 自定义片段\r\n" + txtExtra.Text, new UTF8Encoding(false));
                Log("已写入 " + p);
            }
            catch (Exception ex)
            {
                Log("保存失败：" + ex.Message);
                MessageBox.Show("保存失败：" + ex.Message, "失败");
            }
        }

        private void RefreshRunlog()
        {
            try
            {
                string dir = Path.Combine(SteamDir(), "opensteamtool");
                if (!Directory.Exists(dir)) { txtRunlog.Text = "还没有日志。\r\n只有 Debug 版才会写日志，Release 版不写是正常的。"; return; }
                StringBuilder sb = new StringBuilder();
                string[] files = Directory.GetFiles(dir, "*.log");
                Array.Sort(files);
                foreach (string f in files)
                {
                    sb.AppendLine("===== " + Path.GetFileName(f) + " =====");
                    string[] lines = File.ReadAllLines(f, Encoding.UTF8);
                    int st = lines.Length > 40 ? lines.Length - 40 : 0;
                    for (int k = st; k < lines.Length; k++) sb.AppendLine(lines[k]);
                    sb.AppendLine();
                }
                txtRunlog.Text = sb.ToString().Replace("\n", "\r\n");
            }
            catch (Exception ex) { txtRunlog.Text = "读取日志失败：" + ex.Message; }
        }

        // ------------------------------------------------------------ 搜索
        private void DoSearch()
        {
            string term = txtTerm.Text.Trim();
            if (term.Length == 0) { Log("先输入游戏名，或者贴商店链接"); return; }
            long direct = ParseAppId(term);
            if (direct > 0 && !Regex.IsMatch(term, @"[a-zA-Z\u4e00-\u9fa5]{3,}"))
            {
                AddGame(direct, "AppID " + direct);
                txtTerm.Text = "";
                return;
            }
            lstFound.Items.Clear();
            lstFound.Items.Add("搜索中…");
            Log("正在搜索：" + term);
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<FindItem> res = new List<FindItem>();
                string err = null;
                try { res = SteamSearch.Search(term); }
                catch (Exception ex) { err = ex.Message; }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        lstFound.Items.Clear();
                        if (err != null)
                        {
                            lstFound.Items.Add("搜索失败：" + err + "（可以直接贴商店链接）");
                            Log("搜索失败：" + err);
                            return;
                        }
                        if (res.Count == 0)
                        {
                            lstFound.Items.Add("没搜到，换个名字或直接贴商店链接");
                            return;
                        }
                        foreach (FindItem it in res) lstFound.Items.Add(it);
                        Log("搜到 " + res.Count + " 个结果");
                    });
                }
                catch { }
            });
        }

        private Button SmallBtn(string text, int x, int y, int w, Action onClick)
        {
            Button b = new Button();
            b.Text = text;
            b.SetBounds(x, y, w, 28);
            b.Click += delegate { try { onClick(); } catch (Exception ex) { Log("操作失败：" + ex.Message); } };
            return b;
        }

        // ------------------------------------------------------------ 给朋友打包
        private void MakeFriendPackage()
        {
            FolderBrowserDialog f = new FolderBrowserDialog();
            f.Description = "选一个空文件夹，装给朋友的那份";
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (Directory.Exists(desk)) f.SelectedPath = desk;
            if (f.ShowDialog() != DialogResult.OK) return;
            try
            {
                string dir = f.SelectedPath;
                string exe = Application.ExecutablePath;
                File.Copy(exe, Path.Combine(dir, "OSTool.exe"), true);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# OSTool 游戏清单 v1");
                foreach (Game g in Cfg.Games) sb.AppendLine(g.Id + "|" + g.Name);
                File.WriteAllText(Path.Combine(dir, "游戏清单.ostool"), sb.ToString(), new UTF8Encoding(false));
                StringBuilder rd = new StringBuilder();
                rd.AppendLine("怎么用：");
                rd.AppendLine("1. 双击 OSTool.exe，弹权限点“是”");
                rd.AppendLine("2. 点“一键装好 / 修复”（Steam 开着会让你先关，装完自动开）");
                rd.AppendLine("3. 到“② 同时玩的游戏”，点“导入清单”选同目录的 游戏清单.ostool，再点“保存并应用”");
                rd.AppendLine("4. 如果只是想能同时玩，别勾“写入 Lua 解锁”");
                File.WriteAllText(Path.Combine(dir, "给朋友看.txt"), rd.ToString(), new UTF8Encoding(false));
                Log("已生成给朋友的包：" + dir + "（" + Cfg.Games.Count + " 个游戏）");
                if (MessageBox.Show("打包好了，放在：\r\n" + dir + "\r\n\r\n把这个文件夹压缩后发给朋友。\r\n现在打开这个文件夹？",
                        "完成", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    OpenPath(dir);
            }
            catch (Exception ex)
            {
                Log("打包失败：" + ex.Message);
                MessageBox.Show("打包失败：" + ex.Message, "失败");
            }
        }

        // ------------------------------------------------------------ 在线修复启动
        private void LaunchOnlinefix()
        {
            string exe = Path.Combine(SteamDir(), "steam.exe");
            if (!File.Exists(exe)) { MessageBox.Show("先选对 Steam 目录。", "提示"); return; }
            if (MessageBox.Show("会用 -onlinefix 参数启动 Steam：\r\n让需要大厅匹配的游戏基于 480 联机。\r\n"
                    + "同一时间只能跑一个这样的游戏。\r\n\r\n先帮你关掉当前 Steam 再这样启动？",
                    "在线修复启动", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            ShutdownSteam(SteamDir());
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, "-onlinefix");
                psi.WorkingDirectory = SteamDir();
                psi.UseShellExecute = true;
                Process.Start(psi);
                Log("已用 -onlinefix 启动 Steam");
            }
            catch (Exception ex) { Log("启动失败：" + ex.Message); }
            RefreshState();
        }

        // ------------------------------------------------------------ 检查内核更新
        private void CheckKernelUpdate()
        {
            Log("正在检查内核更新…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string tag = null;
                string err = null;
                try
                {
                    string body = SteamSearch.HttpGet("https://api.github.com/repos/huanyuejue/OpenSteamTool/releases/latest");
                    Dictionary<string, object> d = Json.Parse(body) as Dictionary<string, object>;
                    if (d != null && d.ContainsKey("tag_name")) tag = d["tag_name"] as string;
                }
                catch (Exception ex) { err = ex.Message; }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (err != null)
                        {
                            Log("检查更新失败：" + err);
                            MessageBox.Show("连不上 GitHub（国内网络常见）。\r\n不影响使用，现在内置的是 " + KernelVersion + "。", "检查更新");
                            return;
                        }
                        if (tag == null)
                        {
                            MessageBox.Show("没取到版本号，稍后再试。", "检查更新");
                            return;
                        }
                        string t = tag.TrimStart('v', 'V');
                        Log("上游最新内核：" + t + "，本程序内置：" + KernelVersion);
                        if (t == KernelVersion)
                            MessageBox.Show("已经是最新内核（" + KernelVersion + "）。", "检查更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        else
                            MessageBox.Show("上游有新内核：" + t + "（本程序内置 " + KernelVersion + "）。\r\n\r\n"
                                + "内核更新一般是为了跟上 Steam 版本，遇到装好却不起作用时值得去项目页下新版。\r\n"
                                + "https://github.com/huanyuejue/OpenSteamTool/releases", "发现新版本", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    });
                }
                catch { }
            });
        }

        // ------------------------------------------------------------ 批量粘贴
        private void DoBatchPaste()
        {
            using (BatchForm dlg = new BatchForm())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                List<long> ids = MainForm.IdsFromText(dlg.Text2);
                foreach (string line in dlg.Text2.Split('\n'))
                {
                    string l = line.Trim();
                    if (l.Length == 0) continue;
                    int bar = l.IndexOf('|');
                    string head = bar > 0 ? l.Substring(0, bar) : l;
                    long id;
                    if (long.TryParse(head.Trim(), out id) && id > 0 && !ids.Contains(id)) ids.Add(id);
                }
                if (ids.Count == 0) { Log("没解析出 AppID"); return; }
                foreach (long id in ids) AddGameWithName(id);
                Log("批量添加了 " + ids.Count + " 个，记得点「保存并应用」");
            }
        }

        // ------------------------------------------------------------ 拖拽添加
        private void WireDrop(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += OnDragEnter;
            c.DragDrop += OnDragDrop;
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)
                || e.Data.GetDataPresent(DataFormats.Text)
                || e.Data.GetDataPresent("UniformResourceLocator"))
                e.Effect = DragDropEffects.Copy;
            else
                e.Effect = DragDropEffects.None;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            List<long> ids = new List<long>();
            try
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                    if (files != null)
                        foreach (string f in files) ids.AddRange(IdsFromFile(f));
                }
                if (e.Data.GetDataPresent("UniformResourceLocator"))
                    ids.AddRange(IdsFromText(e.Data.GetData("UniformResourceLocator") as string));
                if (ids.Count == 0 && e.Data.GetDataPresent(DataFormats.Text))
                    ids.AddRange(IdsFromText(e.Data.GetData(DataFormats.Text) as string));
            }
            catch (Exception ex) { Log("拖放解析失败：" + ex.Message); }

            List<long> uniq = new List<long>();
            foreach (long id in ids) if (!uniq.Contains(id)) uniq.Add(id);
            if (uniq.Count == 0)
            {
                Log("没从拖进来的东西里认出 AppID。支持：桌面上的游戏快捷方式(.lnk/.url)、商店链接、"
                    + "游戏目录或 exe（同目录有 steam_appid.txt）、.ostool 清单。");
                return;
            }
            if (uniq.Count > 60)
            {
                if (MessageBox.Show("这次要添加 " + uniq.Count + " 个 AppID，确认？", "批量添加",
                        MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            }
            foreach (long id in uniq) AddGameWithName(id);
            Log("拖拽添加了 " + uniq.Count + " 个，记得点「保存并应用」");
        }

        private static string ReadLoose(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            StringBuilder sb = new StringBuilder(b.Length);
            foreach (byte x in b)
            {
                if (x == 0) continue;
                sb.Append((char)x);
            }
            return sb.ToString();
        }

        internal static List<long> IdsFromText(string text)
        {
            List<long> ids = new List<long>();
            if (string.IsNullOrEmpty(text)) return ids;
            string t = text;
            string all = t.Trim();
            if (Regex.IsMatch(all, @"^\d{2,9}$"))
            {
                long only;
                if (long.TryParse(all, out only)) ids.Add(only);
                return ids;
            }
            string[] pats = new string[]
            {
                @"steam://(?:rungameid|run|store|install|launch)/(\d+)",
                @"-applaunch\s+(\d+)",
                @"store\.steampowered\.com/app/(\d+)",
                @"steamcommunity\.com/app/(\d+)",
                @"""appid""\s+""(\d+)""",
                @"\bappid\s*[=:]\s*""?(\d+)"
            };
            foreach (string pat in pats)
            {
                foreach (Match m in Regex.Matches(t, pat, RegexOptions.IgnoreCase))
                {
                    long id;
                    if (long.TryParse(m.Groups[1].Value, out id) && id > 0 && !ids.Contains(id)) ids.Add(id);
                }
            }
            return ids;
        }

        internal static List<long> IdsFromFile(string path)
        {
            List<long> ids = new List<long>();
            try
            {
                if (Directory.Exists(path))
                {
                    string sa = Path.Combine(path, "steam_appid.txt");
                    if (File.Exists(sa)) ids.AddRange(IdsFromText(File.ReadAllText(sa)));
                    return ids;
                }
                if (!File.Exists(path)) return ids;
                string ext = Path.GetExtension(path).ToLowerInvariant();

                if (ext == ".lnk")
                {
                    string target, args;
                    if (ResolveLnk(path, out target, out args))
                    {
                        ids.AddRange(IdsFromText(args));
                        if (ids.Count == 0 && !string.IsNullOrEmpty(target))
                        {
                            string dir = Path.GetDirectoryName(target);
                            if (dir != null)
                            {
                                string sa = Path.Combine(dir, "steam_appid.txt");
                                if (File.Exists(sa)) ids.AddRange(IdsFromText(File.ReadAllText(sa)));
                            }
                        }
                    }
                    if (ids.Count == 0) ids.AddRange(IdsFromText(ReadLoose(path)));
                    return ids;
                }

                if (ext == ".exe")
                {
                    string dir = Path.GetDirectoryName(path);
                    if (dir != null)
                    {
                        string sa = Path.Combine(dir, "steam_appid.txt");
                        if (File.Exists(sa)) ids.AddRange(IdsFromText(File.ReadAllText(sa)));
                    }
                    return ids;
                }

                if (ext == ".ostool")
                {
                    foreach (string raw in File.ReadAllLines(path))
                    {
                        string l = raw.Trim();
                        if (l.Length == 0 || l.StartsWith("#")) continue;
                        int bar = l.IndexOf('|');
                        string head = bar > 0 ? l.Substring(0, bar) : l;
                        long oid;
                        if (long.TryParse(head.Trim(), out oid) && oid > 0 && !ids.Contains(oid)) ids.Add(oid);
                    }
                    if (ids.Count > 0) return ids;
                }
                ids.AddRange(IdsFromText(File.ReadAllText(path)));
                if (ids.Count == 0) ids.AddRange(IdsFromText(ReadLoose(path)));
            }
            catch { }
            return ids;
        }

        private static bool ResolveLnk(string path, out string target, out string args)
        {
            target = null;
            args = null;
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return false;
                object shell = Activator.CreateInstance(t);
                object lnk = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
                    null, shell, new object[] { path });
                object o1 = t.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, lnk, null);
                object o2 = t.InvokeMember("Arguments", System.Reflection.BindingFlags.GetProperty, null, lnk, null);
                target = o1 as string;
                args = o2 as string;
                return true;
            }
            catch { return false; }
        }

        private static Dictionary<long, string> _libNames;

        internal static string LibraryName(long id)
        {
            if (_libNames == null)
            {
                _libNames = new Dictionary<long, string>();
                try
                {
                    foreach (Game g in ScanLibrary(Cfg.SteamDir.Length > 0 ? Cfg.SteamDir : DetectSteam()))
                        if (!_libNames.ContainsKey(g.Id)) _libNames[g.Id] = g.Name;
                }
                catch { }
            }
            string n;
            return _libNames.TryGetValue(id, out n) ? n : null;
        }

        private void AddGameWithName(long id)
        {
            string local = LibraryName(id);
            if (!string.IsNullOrEmpty(local))
            {
                AddGame(id, local);
                return;
            }
            AddGame(id, "AppID " + id);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string n = SteamSearch.GetAppName(id);
                if (string.IsNullOrEmpty(n)) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        foreach (Game g in Cfg.Games) if (g.Id == id) g.Name = n;
                        SyncGamesToList();
                        Log("补上名字：" + id + " = " + n);
                    });
                }
                catch { }
            });
        }

        // ------------------------------------------------------------ 库扫描
        internal static List<Game> ScanLibrary(string steam)
        {
            List<Game> found = new List<Game>();
            try
            {
                List<string> roots = new List<string>();
                roots.Add(steam);
                string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    string text = File.ReadAllText(vdf, Encoding.UTF8);
                    foreach (Match m in Regex.Matches(text, "\"path\"\\s*\"([^\"]+)\""))
                    {
                        string p = m.Groups[1].Value.Replace("\\\\", "\\");
                        if (!roots.Contains(p)) roots.Add(p);
                    }
                }
                foreach (string root in roots)
                {
                    string dir = Path.Combine(root, "steamapps");
                    if (!Directory.Exists(dir)) continue;
                    foreach (string acf in Directory.GetFiles(dir, "appmanifest_*.acf"))
                    {
                        try
                        {
                            string t = File.ReadAllText(acf, Encoding.UTF8);
                            Match ma = Regex.Match(t, "\"appid\"\\s*\"(\\d+)\"");
                            Match mn = Regex.Match(t, "\"name\"\\s*\"([^\"]*)\"");
                            if (ma.Success && mn.Success)
                            {
                                long id = long.Parse(ma.Groups[1].Value);
                                bool dup = false;
                                foreach (Game g in found) if (g.Id == id) dup = true;
                                if (!dup) found.Add(new Game(id, mn.Groups[1].Value));
                            }
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex) { Log("扫描出错：" + ex.Message); }
            found.Sort(delegate(Game a, Game b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return found;
        }

        private void ImportLibrary()
        {
            string steam = SteamDir();
            if (!File.Exists(Path.Combine(steam, "steam.exe"))) { MessageBox.Show("先选对 Steam 目录。", "提示"); return; }
            Log("正在扫描本机 Steam 库…");
            _libNames = null;
            List<Game> found = ScanLibrary(steam);
            Log("扫到 " + found.Count + " 个已安装游戏");
            if (found.Count == 0) { MessageBox.Show("没扫到游戏。可能是库在别的盘或还没下载过。", "提示"); return; }
            using (LibPicker dlg = new LibPicker(found, Cfg.Games))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    int added = 0;
                    foreach (Game g in dlg.Picked)
                    {
                        bool dup = false;
                        foreach (Game x in Cfg.Games) if (x.Id == g.Id) dup = true;
                        if (!dup) { Cfg.Games.Add(g); added++; }
                    }
                    Cfg.Games.Sort(delegate(Game a, Game b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
                    SyncGamesToList();
                    Log("从库里加入了 " + added + " 个");
                }
            }
        }

        // ------------------------------------------------------------ 导入导出
        private void ExportList()
        {
            SaveFileDialog s = new SaveFileDialog();
            s.Filter = "OSTool 清单 (*.ostool)|*.ostool|文本文件 (*.txt)|*.txt";
            s.FileName = "ostool-清单.ostool";
            if (s.ShowDialog() != DialogResult.OK) return;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# OSTool 游戏清单 v1");
            foreach (Game g in Cfg.Games) sb.AppendLine(g.Id + "|" + g.Name);
            File.WriteAllText(s.FileName, sb.ToString(), new UTF8Encoding(false));
            Log("已导出：" + s.FileName);
        }

        private void ImportList()
        {
            OpenFileDialog o = new OpenFileDialog();
            o.Filter = "OSTool 清单 (*.ostool;*.txt)|*.ostool;*.txt|所有文件 (*.*)|*.*";
            if (o.ShowDialog() != DialogResult.OK) return;
            int added = 0;
            try
            {
                foreach (string raw in File.ReadAllLines(o.FileName, Encoding.UTF8))
                {
                    string l = raw.Trim();
                    if (l.Length == 0 || l.StartsWith("#")) continue;
                    int bar = l.IndexOf('|');
                    long id = bar > 0 ? ParseAppId(l.Substring(0, bar)) : ParseAppId(l);
                    if (id <= 0) continue;
                    string name = bar > 0 ? l.Substring(bar + 1).Trim() : ("AppID " + id);
                    bool dup = false;
                    foreach (Game x in Cfg.Games) if (x.Id == id) dup = true;
                    if (!dup) { Cfg.Games.Add(new Game(id, name)); added++; }
                }
                Cfg.Games.Sort(delegate(Game a, Game b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
                SyncGamesToList();
                Log("导入完成，新增 " + added + " 个");
            }
            catch (Exception ex) { MessageBox.Show("导入失败：" + ex.Message, "失败"); }
        }
    }

    // ---------------------------------------------------------------- 搜索项
    internal class FindItem
    {
        public long Id;
        public string Name;
        public override string ToString() { return Name + "   [" + Id + "]"; }
    }

    internal static class SteamSearch
    {
        public static List<FindItem> Search(string term)
        {
            string url = "https://store.steampowered.com/api/storesearch/?term=" +
                         Uri.EscapeDataString(term) + "&l=schinese&cc=CN";
            string body = HttpGet(url);
            List<FindItem> list = new List<FindItem>();
            object root = Json.Parse(body);
            Dictionary<string, object> d = root as Dictionary<string, object>;
            if (d == null || !d.ContainsKey("items")) return list;
            List<object> items = d["items"] as List<object>;
            if (items == null) return list;
            foreach (object o in items)
            {
                Dictionary<string, object> it = o as Dictionary<string, object>;
                if (it == null) continue;
                if (!it.ContainsKey("id") || !it.ContainsKey("name")) continue;
                long id = (long)(double)it["id"];
                string name = it["name"] as string;
                if (id > 0) list.Add(new FindItem { Id = id, Name = name });
            }
            return list;
        }

        public static string GetAppName(long appid)
        {
            try
            {
                string body = HttpGet("https://store.steampowered.com/api/appdetails?appids=" + appid
                    + "&l=schinese&filters=basic&cc=CN");
                Dictionary<string, object> root = Json.Parse(body) as Dictionary<string, object>;
                if (root == null) return null;
                object node;
                if (!root.TryGetValue(appid.ToString(), out node)) return null;
                Dictionary<string, object> d = node as Dictionary<string, object>;
                if (d == null) return null;
                object ok;
                if (!d.TryGetValue("success", out ok) || !(ok is bool) || !(bool)ok) return null;
                object dataObj;
                if (!d.TryGetValue("data", out dataObj)) return null;
                Dictionary<string, object> data = dataObj as Dictionary<string, object>;
                if (data == null) return null;
                object nm;
                if (!data.TryGetValue("name", out nm)) return null;
                return nm as string;
            }
            catch { return null; }
        }

        public static string HttpGet(string url)
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
            catch { }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) OSTool/1.0";
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;
            req.Accept = "application/json";
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream st = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                return sr.ReadToEnd();
        }
    }

    // ---------------------------------------------------------------- 启动选项对话框
    internal class LaunchOptForm : Form
    {
        private CheckBox chkOnline, chkReal;
        private TextBox txtExtra;
        private Label lblPreview;
        public string Result = "";
        private long _appid;

        public LaunchOptForm(long appid, string current)
        {
            _appid = appid;
            Text = "启动选项 · AppID " + appid;
            ClientSize = new Size(520, 268);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);

            Label l0 = new Label();
            l0.Text = "这些参数会写进 Steam 的「启动选项」（localconfig.vdf），下次启动游戏生效。";
            l0.SetBounds(14, 12, 490, 36);
            Controls.Add(l0);

            chkOnline = new CheckBox();
            chkOnline.Text = "联机修复  -onlinefix   （让对方能进你的大厅，两边都要开）";
            chkOnline.SetBounds(14, 52, 480, 22);
            Controls.Add(chkOnline);

            chkReal = new CheckBox();
            chkReal.Text = "卡加载 / 黑屏时再加上  -realappid";
            chkReal.SetBounds(14, 78, 480, 22);
            Controls.Add(chkReal);

            Label l1 = new Label();
            l1.Text = "其它参数（原样追加，例如 -dx11 -novid -windowed）:";
            l1.SetBounds(14, 108, 480, 20);
            Controls.Add(l1);

            txtExtra = new TextBox();
            txtExtra.SetBounds(14, 130, 490, 24);
            Controls.Add(txtExtra);

            lblPreview = new Label();
            lblPreview.SetBounds(14, 162, 490, 20);
            lblPreview.ForeColor = Color.FromArgb(0, 120, 212);
            Controls.Add(lblPreview);

            Label l2 = new Label();
            l2.SetBounds(14, 186, 490, 20);
            l2.ForeColor = Color.DimGray;
            l2.Text = "提示：清空所有内容并保存 = 恢复默认启动。";
            Controls.Add(l2);

            Button ok = new Button();
            ok.Text = "保存";
            ok.SetBounds(302, 216, 96, 32);
            ok.DialogResult = DialogResult.OK;
            ok.Click += delegate { Build(); };
            Controls.Add(ok);

            Button no = new Button();
            no.Text = "取消";
            no.SetBounds(406, 216, 96, 32);
            no.DialogResult = DialogResult.Cancel;
            Controls.Add(no);

            AcceptButton = ok;
            CancelButton = no;

            // 用当前值回填
            string rest = current == null ? "" : current;
            if (rest.IndexOf("-onlinefix", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                chkOnline.Checked = true;
                rest = Regex.Replace(rest, @"-onlinefix\b", "", RegexOptions.IgnoreCase);
            }
            if (rest.IndexOf("-realappid", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                chkReal.Checked = true;
                rest = Regex.Replace(rest, @"-realappid\b", "", RegexOptions.IgnoreCase);
            }
            txtExtra.Text = Regex.Replace(rest, @"\s+", " ").Trim();

            chkOnline.CheckedChanged += delegate { Build(); };
            chkReal.CheckedChanged += delegate { Build(); };
            txtExtra.TextChanged += delegate { Build(); };
            Build();
        }

        private void Build()
        {
            List<string> parts = new List<string>();
            if (chkOnline.Checked) parts.Add("-onlinefix");
            if (chkReal.Checked) parts.Add("-realappid");
            string extra = txtExtra.Text.Trim();
            if (extra.Length > 0) parts.Add(extra);
            Result = string.Join(" ", parts.ToArray());
            lblPreview.Text = "保存后：" + (Result.Length == 0 ? "(无启动参数)" : Result);
        }
    }

    // ---------------------------------------------------------------- 批量粘贴框
    internal class BatchForm : Form
    {
        private TextBox box;
        public string Text2 { get { return box == null ? "" : box.Text; } }

        public BatchForm()
        {
            Text = "批量粘贴 AppID / 商店链接（一行一个）";
            ClientSize = new Size(560, 380);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Microsoft YaHei UI", 9F);

            Label l = new Label();
            l.Text = "支持一行一个：AppID、steam://rungameid/xxx、商店链接、或 1234|游戏名";
            l.SetBounds(12, 10, 530, 20);
            Controls.Add(l);

            box = new TextBox();
            box.Multiline = true;
            box.ScrollBars = ScrollBars.Both;
            box.WordWrap = false;
            box.AcceptsReturn = true;
            box.Font = new Font("Consolas", 9F);
            box.SetBounds(12, 34, 536, 292);
            box.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            Controls.Add(box);

            Button ok = new Button();
            ok.Text = "解析并加入";
            ok.DialogResult = DialogResult.OK;
            ok.SetBounds(356, 336, 100, 30);
            ok.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            Controls.Add(ok);

            Button no = new Button();
            no.Text = "取消";
            no.DialogResult = DialogResult.Cancel;
            no.SetBounds(464, 336, 84, 30);
            no.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            Controls.Add(no);

            AcceptButton = ok;
            CancelButton = no;
        }
    }

    // ---------------------------------------------------------------- 库选择框
    internal class LibPicker : Form
    {
        public List<Game> Picked = new List<Game>();
        private ListView lv;

        public LibPicker(List<Game> all, List<Game> existing)
        {
            Text = "选择已安装的游戏（可多选）";
            ClientSize = new Size(560, 520);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            Font = new Font("Microsoft YaHei UI", 9F);
            lv = new ListView();
            lv.View = View.Details;
            lv.CheckBoxes = true;
            lv.FullRowSelect = true;
            lv.Dock = DockStyle.Fill;
            lv.Columns.Add("AppID", 100);
            lv.Columns.Add("游戏", 420);
            foreach (Game g in all)
            {
                bool already = false;
                foreach (Game x in existing) if (x.Id == g.Id) already = true;
                ListViewItem it = new ListViewItem(g.Id.ToString());
                it.SubItems.Add(g.Name + (already ? "   （已在列表）" : ""));
                it.Tag = g;
                it.Checked = false;
                lv.Items.Add(it);
            }
            Controls.Add(lv);

            Panel p = new Panel();
            p.Dock = DockStyle.Bottom;
            p.Height = 46;
            Controls.Add(p);

            Button ok = new Button();
            ok.Text = "加入列表";
            ok.DialogResult = DialogResult.OK;
            ok.Location = new Point(360, 8);
            ok.Size = new Size(90, 30);
            ok.Click += delegate
            {
                Picked.Clear();
                foreach (ListViewItem it in lv.Items)
                    if (it.Checked) Picked.Add((Game)it.Tag);
                if (Picked.Count == 0) { DialogResult = DialogResult.Cancel; }
            };
            p.Controls.Add(ok);

            Button all2 = new Button();
            all2.Text = "全选";
            all2.Location = new Point(260, 8);
            all2.Size = new Size(90, 30);
            all2.Click += delegate { foreach (ListViewItem it in lv.Items) it.Checked = true; };
            p.Controls.Add(all2);

            Button no = new Button();
            no.Text = "取消";
            no.DialogResult = DialogResult.Cancel;
            no.Location = new Point(458, 8);
            no.Size = new Size(90, 30);
            p.Controls.Add(no);
        }
    }


    // ---------------------------------------------------------------- 命令行自检
    internal static class SelfTest
    {
        public static void Run()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("OSTool selftest " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            bool admin = false;
            try
            {
                System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent();
                System.Security.Principal.WindowsPrincipal pr = new System.Security.Principal.WindowsPrincipal(id);
                admin = pr.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { }
            sb.AppendLine("admin = " + admin);
            sb.AppendLine("os    = " + Environment.OSVersion.VersionString + "  x64=" + Environment.Is64BitOperatingSystem);
            sb.AppendLine("cli   = " + Environment.Version);
            string steam = MainForm.DetectSteam();
            sb.AppendLine("steam = " + steam);
            sb.AppendLine("steam.exe exists = " + File.Exists(Path.Combine(steam, "steam.exe")));
            foreach (string n in new string[] { "dwmapi.dll", "xinput1_4.dll", "OpenSteamTool.dll" })
            {
                string f = Path.Combine(steam, n);
                sb.AppendLine("  " + n + " = " + (File.Exists(f) ? "有 " + new FileInfo(f).Length : "无"));
            }
            string toml = Path.Combine(steam, "opensteamtool.toml");
            sb.AppendLine("toml  = " + (File.Exists(toml) ? "有" : "无"));
            string lua = Path.Combine(steam, "config", "lua");
            sb.AppendLine("lua dir = " + (Directory.Exists(lua) ? "有 " + Directory.GetFiles(lua, "*.lua").Length + " 个 lua" : "无"));
            try
            {
                Directory.CreateDirectory(Cfg.DataDir);
                sb.AppendLine("data  = " + Cfg.DataDir + " writable=" + true);
                File.WriteAllText(Path.Combine(Cfg.DataDir, "selftest.txt"), sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex) { sb.AppendLine("data  = 写入失败 " + ex.Message); }
            string outp = Path.Combine(Path.GetTempPath(), "ostool_selftest.txt");
            try { File.WriteAllText(outp, sb.ToString(), new UTF8Encoding(false)); } catch { }
            try
            {
                IntPtr h = GetStdHandle(-11);
                Console.Write(sb.ToString());
            }
            catch { }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern IntPtr GetStdHandle(int nStdHandle);
    }


    // ---------------------------------------------------------------- 命令行模式
    internal static class Cli
    {
        public static void Run(string[] args)
        {
            StringBuilder sb = new StringBuilder();
            MainForm.LogSink = delegate(string m) { sb.AppendLine("  * " + m); };

            string cmd = args[0].ToLowerInvariant();
            string steam = null;
            bool lua = false;
            bool fs = true;
            List<long> appids = new List<long>();
            for (int i = 1; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--steam" && i + 1 < args.Length) { steam = args[++i]; }
                else if (a == "--appids" && i + 1 < args.Length)
                {
                    foreach (string part in args[++i].Split(','))
                    {
                        long id;
                        if (long.TryParse(part.Trim(), out id) && id > 0) appids.Add(id);
                    }
                }
                else if (a == "--lua") lua = true;
                else if (a == "--nofs") fs = false;
            }

            Cfg.Load();
            if (steam == null || steam.Length == 0)
                steam = Cfg.SteamDir.Length > 0 ? Cfg.SteamDir : MainForm.DetectSteam();
            steam = MainForm.NormPath(steam);
            Cfg.SteamDir = steam;
            if (appids.Count > 0)
            {
                Cfg.Games = new List<Game>();
                foreach (long id in appids) Cfg.Games.Add(new Game(id, "AppID " + id));
            }
            Cfg.WriteLua = lua;
            Cfg.FamilyShare = fs;

            sb.AppendLine("cmd   = " + cmd);
            sb.AppendLine("steam = " + steam + "  (steam.exe=" + File.Exists(Path.Combine(steam, "steam.exe")) + ")");
            try
            {
                if (cmd == "--drop")
                {
                    List<long> ids = new List<long>();
                    for (int i = 1; i < args.Length; i++)
                        foreach (long id in MainForm.IdsFromFile(args[i]))
                            if (!ids.Contains(id)) ids.Add(id);
                    sb.AppendLine("parsed  = " + ids.Count + " 个");
                    foreach (long id in ids)
                    {
                        string name = MainForm.LibraryName(id);
                        if (string.IsNullOrEmpty(name)) name = SteamSearch.GetAppName(id);
                        if (string.IsNullOrEmpty(name)) name = "AppID " + id;
                        sb.AppendLine("  + " + id + "  " + name);
                        if (!Cfg.Games.Exists(delegate(Game g) { return g.Id == id; }))
                            Cfg.Games.Add(new Game(id, name));
                    }
                    Cfg.Save();
                }
                else if (cmd == "--launchopt-parse")
                {
                    string input = args.Length > 1 ? args[1] : "";
                    using (LaunchOptForm f = new LaunchOptForm(0, input))
                    {
                        f.CreateControl();
                        sb.AppendLine("in  = [" + input + "]");
                        sb.AppendLine("out = [" + f.Result + "]");
                    }
                }
                else if (cmd == "--netfix" || cmd == "--netoff" || cmd == "--netstatus")
                {
                    List<long> ids = new List<long>();
                    for (int i = 1; i < args.Length; i++)
                    {
                        long v;
                        if (long.TryParse(args[i], out v) && v > 0) ids.Add(v);
                    }
                    if (cmd != "--netstatus")
                    {
                        MainForm.SetNetFix(steam, ids, cmd == "--netfix", false);
                        sb.AppendLine("netfix " + (cmd == "--netfix" ? "ON" : "OFF") + " for " + ids.Count + " appid(s)");
                    }
                    Dictionary<long, string> flags = MainForm.ReadNetFlags(steam);
                    sb.AppendLine("apps with -onlinefix: " + flags.Count);
                    foreach (KeyValuePair<long, string> kv in flags)
                        sb.AppendLine("  " + kv.Key + "  =>  " + kv.Value);
                    sb.AppendLine("---- raw LaunchOptions in localconfig ----");
                    foreach (string f in MainForm.LocalConfigs(steam))
                    {
                        try
                        {
                            string t = File.ReadAllText(f, Encoding.UTF8);
                            KvNode apps = Vdf.Apps(t);
                            sb.AppendLine("file: " + f + "  apps=" + (apps == null ? -1 : apps.Children.Count));
                            if (apps != null)
                                foreach (KvNode c in apps.Children)
                                {
                                    string lo = Vdf.GetLaunch(apps, long.Parse(c.Key));
                                    if (lo.Length > 0) sb.AppendLine("  " + c.Key + " : " + lo);
                                }
                        }
                        catch (Exception ex) { sb.AppendLine("  err " + ex.Message); }
                    }
                }
                else if (cmd == "--install") MainForm.InstallTo(steam);
                else if (cmd == "--uninstall") MainForm.UninstallFrom(steam);
                else if (cmd != "--status") sb.AppendLine("unknown cmd");
            }
            catch (Exception ex)
            {
                sb.AppendLine("EXCEPTION: " + ex.Message);
                sb.AppendLine(ex.StackTrace);
            }

            sb.AppendLine();
            sb.AppendLine("---- files ----");
            foreach (string n in new string[] { "dwmapi.dll", "xinput1_4.dll", "OpenSteamTool.dll" })
            {
                string f = Path.Combine(steam, n);
                sb.AppendLine("  " + n.PadRight(20) + (File.Exists(f) ? new FileInfo(f).Length.ToString() : "none"));
            }
            string toml = Path.Combine(steam, "opensteamtool.toml");
            sb.AppendLine();
            sb.AppendLine("---- opensteamtool.toml ----");
            if (File.Exists(toml)) sb.AppendLine(File.ReadAllText(toml, Encoding.UTF8));
            else sb.AppendLine("(none)");
            string luaf = Path.Combine(steam, "config", "lua", "ostool.lua");
            sb.AppendLine("---- ostool.lua ----");
            if (File.Exists(luaf)) sb.AppendLine(File.ReadAllText(luaf, Encoding.UTF8));
            else sb.AppendLine("(none)");
            sb.AppendLine("---- backups ----");
            string broot = Path.Combine(Cfg.DataDir, "backup");
            if (Directory.Exists(broot))
            {
                foreach (string d in Directory.GetDirectories(broot))
                {
                    sb.AppendLine("  " + Path.GetFileName(d) + " : " + Directory.GetFiles(d).Length + " files");
                    foreach (string f in Directory.GetFiles(d))
                        sb.AppendLine("      " + Path.GetFileName(f) + " " + new FileInfo(f).Length);
                }
            }
            else sb.AppendLine("(none)");

            string outp = Path.Combine(Path.GetTempPath(), "ostool_cli.txt");
            try { File.WriteAllText(outp, sb.ToString(), new UTF8Encoding(false)); } catch { }
            try { Console.Write(sb.ToString()); } catch { }
        }
    }

    // ---------------------------------------------------------------- 入口
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
            catch { }
            if (args != null && args.Length > 0)
            {
                string a = args[0].ToLowerInvariant();
                if (a == "--selftest") { SelfTest.Run(); return; }
                if (a == "--install" || a == "--uninstall" || a == "--status" || a == "--drop"
                    || a == "--netfix" || a == "--netoff" || a == "--netstatus"
                    || a == "--launchopt-parse") { Cli.Run(args); return; }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
