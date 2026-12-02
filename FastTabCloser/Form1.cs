using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using static System.Windows.Forms.VisualStyles.VisualStyleElement.Button;

namespace FastTabCloser
{
    public partial class Form1 : Form
    {
        // =========================
        // Win32 API
        // =========================

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(
            IntPtr hWnd,
            int id,
            uint fsModifiers,
            uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(
            IntPtr hWnd,
            int id);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(
            IntPtr hWnd,
            out uint lpdwProcessId);

        // =========================
        // 常量
        // =========================

        private const int HOTKEY_ID = 1001;
        private const int WM_HOTKEY = 0x0312;

        // 不使用组合键
        private const uint MOD_NONE = 0x0000;
        private uint SendCount = 0;//使用次数

        // =========================
        // UI
        // =========================


        // --- UI 控件 ---
        private ComboBox cmbKeys;
        private Label lblProcessNames;
        private TextBox txtProcessNames;
        private System.Windows.Forms.CheckBox chkboxEnglish;
        private Button btnSave;
        private Button btnStop;
        private Label lblTip;

        private bool exitRequested;
        private readonly NameValueCollection languageStrings = LoadLanguageStrings();
        private ContextMenuStrip trayMenu;

        // --- 业务变量 ---
        private Keys targetKey = Keys.None; // 当前绑定的硬件键码
        private HashSet<string> targetBrowsers = new HashSet<string>();

        // 内部类：用于在 ComboBox 中完美绑定键名和键值
        public class KeyItem
        {
            public string DisplayName { get; set; }
            public Keys KeyValue { get; set; }

            public KeyItem(string name, Keys value)
            {
                DisplayName = name;
                KeyValue = value;
            }

            public override string ToString()
            {
                return DisplayName; // 决定在下拉框里显示的文字
            }
        }

        public Form1()
        {
            InitializeComponent();
            InitializeComponentCustom();
        }

        // 动态初始化界面（高宽很小，永远置顶）
        private void InitializeComponentCustom()
        {
            this.cmbKeys = new ComboBox();
            this.lblProcessNames = new Label();
            this.txtProcessNames = new TextBox();
            this.chkboxEnglish = new System.Windows.Forms.CheckBox();
            this.btnSave = new Button();
            this.btnStop = new Button();
            this.lblTip = new Label();
            this.chkboxRun = new System.Windows.Forms.CheckBox();

            // Form 窗体设置
            this.Text = T("Title");
            this.Size = new System.Drawing.Size(240, 470);
            this.FormBorderStyle = FormBorderStyle.FixedToolWindow; // 细边框，禁止调整大小
            this.TopMost = true;                                    // 永远置顶
            this.StartPosition = FormStartPosition.CenterScreen;
            this.ShowInTaskbar = false;

            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add(T("About"), null, (sender, e) => MessageBox.Show("by longware@qq.com", T("About"), MessageBoxButtons.OK, MessageBoxIcon.Information));
            trayMenu.Items.Add(T("Show"), null, (sender, e) => ShowForm());
            trayMenu.Items.Add(T("Exit"), null, (sender, e) =>
            {
                exitRequested = true;
                Close();
            });
            notifyIcon1.ContextMenuStrip = trayMenu;
            notifyIcon1.Text = T("Title");
            notifyIcon1.Visible = true;
            notifyIcon1.DoubleClick += (sender, e) => ShowForm();

            // 提示标签
            this.lblTip.Text = T("HotkeyLabel");
            this.lblTip.Location = new System.Drawing.Point(12, 9);
            this.lblTip.Size = new System.Drawing.Size(200, 15);

            // 下拉选择框
            this.cmbKeys.Location = new System.Drawing.Point(12, 30);
            this.cmbKeys.Size = new System.Drawing.Size(200, 25);
            this.cmbKeys.DropDownStyle = ComboBoxStyle.DropDownList;
            this.cmbKeys.DropDownHeight = 300; // 让下拉列表高度大一点，方便滚轮翻找104键

            this.lblProcessNames.Text = T("ProcessNamesLabel");
            this.lblProcessNames.Size = new System.Drawing.Size(310, 15);
            this.lblProcessNames.Location = new System.Drawing.Point(12, 60);
            this.lblProcessNames.Size = new System.Drawing.Size(200, 15);

            this.txtProcessNames.Location = new System.Drawing.Point(12, 80);
            this.txtProcessNames.Size = new System.Drawing.Size(200, 285);
            this.txtProcessNames.Multiline = true;
            this.txtProcessNames.ScrollBars = ScrollBars.Vertical;
            this.txtProcessNames.Text = Properties.Settings.Default.processname;
            RefreshProcessNames();
            this.txtProcessNames.TextChanged += (sender, e) => RefreshProcessNames();
            this.txtProcessNames.Leave += (sender, e) => SaveProcessNames();

            // 
            // chkboxRun
            // 
            this.chkboxRun.AutoSize = true;
            this.chkboxRun.Location = new System.Drawing.Point(12, 370);
            this.chkboxRun.Name = "chkboxRun";
            this.chkboxRun.Size = new System.Drawing.Size(210, 28);
            this.chkboxRun.Text = T("AutoRun");
            this.chkboxRun.UseVisualStyleBackColor = true;
            this.chkboxRun.CheckedChanged += chkboxRun_CheckedChanged;

            this.chkboxEnglish.AutoSize = true;
            this.chkboxEnglish.Location = new System.Drawing.Point(130, 370);
            this.chkboxEnglish.Text = "English";
            this.chkboxEnglish.Checked = Properties.Settings.Default.LANG == "en";
            this.chkboxEnglish.CheckedChanged += (sender, e) =>
            {
                Properties.Settings.Default.LANG = this.chkboxEnglish.Checked ? "en" : "chs";
                Properties.Settings.Default.Save();
                ApplyLanguage();
            };

            // 确定保存按钮
            this.btnSave.Text = T("Start");
            this.btnSave.Location = new System.Drawing.Point(12, 390);
            this.btnSave.Size = new System.Drawing.Size(100, 30);
            this.btnSave.Click += BtnSave_Click;


            // stop按钮
            this.btnStop.Text = T("Stop");
            this.btnStop.Location = new System.Drawing.Point(112, 390);
            this.btnStop.Size = new System.Drawing.Size(100, 30);
            this.btnStop.Enabled = false;
            this.btnStop.Click += BtnStop_Click;

            // 添加控件
            this.Controls.Add(this.lblTip);
            this.Controls.Add(this.cmbKeys);
            this.Controls.Add(this.lblProcessNames);
            this.Controls.Add(this.txtProcessNames);
            this.Controls.Add(this.chkboxRun);
            this.Controls.Add(this.chkboxEnglish);
            this.Controls.Add(this.btnSave);
            this.Controls.Add(this.btnStop);

            this.FormClosing += Form1_FormClosing;

            this.Shown += (sender, e) => Hide();
            ApplyLanguage();
        }

        private string T(string key)
        {
            string language = Properties.Settings.Default.LANG == "en" ? "en" : "chs";
            return languageStrings[key + "." + language] ?? key;
        }

        private static NameValueCollection LoadLanguageStrings()
        {
            var values = new NameValueCollection();
            var config = new XmlDocument();
            config.Load(AppDomain.CurrentDomain.SetupInformation.ConfigurationFile);
            foreach (XmlNode entry in config.SelectNodes("/configuration/LANGSET/add"))
            {
                if (entry.Attributes["key"] != null && entry.Attributes["value"] != null)
                    values.Add(entry.Attributes["key"].Value, entry.Attributes["value"].Value);
            }
            return values;
        }

        private void ApplyLanguage()
        {
            this.Text = T("Title");
            notifyIcon1.Text = T("Title");
            this.lblTip.Text = T("HotkeyLabel");
            this.lblProcessNames.Text = T("ProcessNamesLabel");
            this.chkboxRun.Text = T("AutoRun");
            this.chkboxEnglish.Location = new System.Drawing.Point(this.chkboxRun.Right + 8, this.chkboxRun.Top);
            this.btnSave.Text = T("Start");
            this.btnStop.Text = T("Stop");
            trayMenu.Items[0].Text = T("About");
            trayMenu.Items[1].Text = T("Show");
            trayMenu.Items[2].Text = T("Exit");
            PopulateStandard104Keys();
        }

        private string NormalizeProcessNames(string value)
        {
            var names = new List<string>();
            foreach (string line in value.Split(new[] { '\r', '\n' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                string name = line.Trim().ToLowerInvariant();
                if (name.Length > 0)
                    names.Add(name);
            }
            return string.Join(System.Environment.NewLine, names);
        }

        private void RefreshProcessNames()
        {
            targetBrowsers.Clear();
            foreach (string line in this.txtProcessNames.Text.Split(new[] { '\r', '\n' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                string name = line.Trim().ToLowerInvariant();
                if (name.Length > 0)
                    targetBrowsers.Add(name);
            }
        }

        private void SaveProcessNames()
        {
            string processNames = NormalizeProcessNames(this.txtProcessNames.Text);
            if (this.txtProcessNames.Text != processNames)
                this.txtProcessNames.Text = processNames;
            Properties.Settings.Default.processname = processNames;
            Properties.Settings.Default.Save();
        }

        private void ShowForm()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        // 核心：精准手动构建标准 104 键盘的全部硬件键位
        private void PopulateStandard104Keys()
        {
            Keys? selectedKey = (cmbKeys.SelectedItem as KeyItem)?.KeyValue;
            cmbKeys.Items.Clear();
            var keyList = new List<KeyItem>();

            // 1. 功能键区 (12个)
            for (int i = 1; i <= 12; i++)
                keyList.Add(new KeyItem(string.Format(T("KeyFunction"), i), Keys.F1 + (i - 1)));

            // 2. 主键盘控制键 (9个)
            keyList.Add(new KeyItem(T("KeyEscape"), Keys.Escape));
            keyList.Add(new KeyItem(T("KeyTab"), Keys.Tab));
            keyList.Add(new KeyItem(T("KeyCapsLock"), Keys.Capital));
            //keyList.Add(new KeyItem("Enter (回车)", Keys.Enter));
            keyList.Add(new KeyItem(T("KeySpace"), Keys.Space));
            //keyList.Add(new KeyItem("Backspace (退格键)", Keys.Back));
            //keyList.Add(new KeyItem("Print Screen (印屏)", Keys.PrintScreen));
            keyList.Add(new KeyItem(T("KeyScrollLock"), Keys.Scroll));
            keyList.Add(new KeyItem(T("KeyPause"), Keys.Pause));

            // 3. 主键盘数字键区 (10个)
            for (int i = 0; i <= 9; i++)
                keyList.Add(new KeyItem(string.Format(T("KeyNumber"), i), Keys.D0 + i));

            // 4. 主键盘字母键区 (26个)
            for (char c = 'A'; c <= 'Z'; c++)
                keyList.Add(new KeyItem(string.Format(T("KeyLetter"), c), (Keys)c));

            // 5. 主键盘标点符号键 (11个)
            keyList.Add(new KeyItem(T("KeyTilde"), Keys.Oemtilde));
            keyList.Add(new KeyItem(T("KeyMinus"), Keys.OemMinus));
            keyList.Add(new KeyItem(T("KeyPlus"), Keys.Oemplus));
            keyList.Add(new KeyItem(T("KeyOpenBracket"), Keys.OemOpenBrackets));
            keyList.Add(new KeyItem(T("KeyCloseBracket"), Keys.Oem6));
            keyList.Add(new KeyItem(T("KeyBackslash"), Keys.Oem5));
            keyList.Add(new KeyItem(T("KeySemicolon"), Keys.Oem1));
            keyList.Add(new KeyItem(T("KeyQuote"), Keys.Oem7));
            keyList.Add(new KeyItem(T("KeyComma"), Keys.Oemcomma));
            keyList.Add(new KeyItem(T("KeyPeriod"), Keys.OemPeriod));
            keyList.Add(new KeyItem(T("KeySlash"), Keys.OemQuestion));

            // 6. 系统修饰键 (9个)
            /*
            keyList.Add(new KeyItem("左 Shift", Keys.LShiftKey));
            keyList.Add(new KeyItem("右 Shift", Keys.RShiftKey));
            keyList.Add(new KeyItem("左 Ctrl", Keys.LControlKey));
            keyList.Add(new KeyItem("右 Ctrl", Keys.RControlKey));
            keyList.Add(new KeyItem("左 Alt", Keys.LMenu));
            keyList.Add(new KeyItem("右 Alt", Keys.RMenu));
            keyList.Add(new KeyItem("左 Win", Keys.LWin));
            keyList.Add(new KeyItem("右 Win", Keys.RWin));
            */
            keyList.Add(new KeyItem(T("KeyMenu"), Keys.Apps));

            // 7. 独立编辑与方向键区 (10个)
            /*
            keyList.Add(new KeyItem("Insert (插入)", Keys.Insert));
            keyList.Add(new KeyItem("Delete (删除)", Keys.Delete));
            keyList.Add(new KeyItem("Home (原位)", Keys.Home));
            keyList.Add(new KeyItem("End (结尾)", Keys.End));
            keyList.Add(new KeyItem("Page Up (上翻页)", Keys.Prior));
            keyList.Add(new KeyItem("Page Down (下翻页)", Keys.Next));
            keyList.Add(new KeyItem("方向键 ↑", Keys.Up));
            keyList.Add(new KeyItem("方向键 ↓", Keys.Down));
            keyList.Add(new KeyItem("方向键 ←", Keys.Left));
            keyList.Add(new KeyItem("方向键 →", Keys.Right));
            */

            // 8. 右侧小键盘区 (17个)
            keyList.Add(new KeyItem(T("KeyNumLock"), Keys.NumLock));
            keyList.Add(new KeyItem(T("KeyDivide"), Keys.Divide));
            keyList.Add(new KeyItem(T("KeyMultiply"), Keys.Multiply));
            keyList.Add(new KeyItem(T("KeySubtract"), Keys.Subtract));
            keyList.Add(new KeyItem(T("KeyAdd"), Keys.Add));
            keyList.Add(new KeyItem(T("KeyDecimal"), Keys.Decimal));
            for (int i = 0; i <= 9; i++)
                keyList.Add(new KeyItem(string.Format(T("KeyNumpad"), i), Keys.NumPad0 + i));

            // 把总计104个键位推入 ComboBox 容器
            foreach (var item in keyList)
            {
                cmbKeys.Items.Add(item);

                if (item.KeyValue == (selectedKey ?? Keys.Oemtilde))
                {
                    cmbKeys.SelectedItem = item;
                }
            }

            // 默认选中第一个(F1)
            //if (cmbKeys.Items.Count > 0) cmbKeys.SelectedIndex = 0;
        }

        // 点击保存触发
        private void BtnSave_Click(object sender, EventArgs e)
        {
            KeyItem selectedItem = cmbKeys.SelectedItem as KeyItem;
            if (selectedItem == null) return;

            // 设置底层生效的目标硬件键值
            targetKey = selectedItem.KeyValue;

            // 先取消旧热键
            UnregisterHotKey(this.Handle, HOTKEY_ID);

            // 注册新热键
            bool success = RegisterHotKey(
                this.Handle,
                HOTKEY_ID,
                MOD_NONE,
                (uint)targetKey);

            if (!success)
            {
                MessageBox.Show(T("HotkeyRegistrationFailed"));
                return;
            }


            //MessageBox.Show($"保存成功！已监控按键：[{selectedItem.DisplayName}]\n\n现在打开 Edge、Chrome、Firefox 等浏览器试试吧！", "通知", MessageBoxButtons.OK, MessageBoxIcon.Information);

            // 显示气球提示
            notifyIcon1.ShowBalloonTip(
                3000, // 显示时间（毫秒）
                T("NotificationTitle"), // 标题
                string.Format(T("MonitoringMessage"), selectedItem.DisplayName), // 内容
                ToolTipIcon.Info // 图标类型
            );

            this.btnSave.Enabled = false;
            this.btnStop.Enabled = true;
        }


        private void BtnStop_Click(object sender, EventArgs e) 
        {
            // 先取消旧热键
            UnregisterHotKey(this.Handle, HOTKEY_ID);

            this.btnSave.Enabled = true;
            this.btnStop.Enabled = false;
        }

        private void chkboxRun_CheckedChanged(object sender, EventArgs e)
        {
            if (chkboxRun.Checked)
            {
                Properties.Settings.Default.autostart = "1";
            }
            else
            {
                Properties.Settings.Default.autostart = "0";
            }
            Properties.Settings.Default.Save();  // 自动保存到用户独立目录
        }
        

        // =========================
        // 热键消息
        // =========================

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                string processName =
                    GetActiveProcessName();

                if (targetBrowsers.Contains(processName))
                {
                    try
                    {
                        // 发送 Ctrl+W
                        SendKeys.Send("^w");
                        SendCount++;
                    }
                    catch
                    {
                    }
                }
            }

            base.WndProc(ref m);
        }

        // 获取前台激活进程的底层名称
        private string GetActiveProcessName()
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return string.Empty;

            GetWindowThreadProcessId(hwnd, out uint pid);
            try
            {
                using (Process proc = Process.GetProcessById((int)pid))
                {
                    return proc.ProcessName.ToLower();
                }
            }
            catch
            {
                return string.Empty;
            }
        }



        // 安全注销
        private void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            SaveProcessNames();
            if (!exitRequested)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            UnregisterHotKey(this.Handle, HOTKEY_ID);
            notifyIcon1.Visible = false;
            notifyIcon1.Dispose();
        }

        private async void Form1_Load(object sender, EventArgs e)
        {
            if (Properties.Settings.Default.autostart == "1")
            {
                this.chkboxRun.Checked = true;

                await Task.Delay(2000);
                this.BeginInvoke(new Action(() => BtnSave_Click(null, EventArgs.Empty)));
            }
        }
    }
}