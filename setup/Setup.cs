// MemBall-Setup.exe: installs MemBall for all users and, run as uninstall.exe /uninstall, removes it again.
// MemBall.exe and LICENSE are embedded as resources by build.bat; the UI text comes from Lang.cs.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("MemBall Setup")]
[assembly: AssemblyProduct("MemBall")]
[assembly: AssemblyDescription("MemBall Setup")]
[assembly: AssemblyVersion("1.3.1.0")]
[assembly: AssemblyFileVersion("1.3.1.0")]
[assembly: AssemblyInformationalVersion("1.3.1")]

static class Setup
{
    public static readonly string Version = "1.3.1";
    public static readonly string DefaultInstallDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MemBall");
    // The folder chosen in the wizard, or resolved from the registry when uninstalling; the paths below follow it.
    public static string InstallDir = DefaultInstallDir;
    static string AppExe { get { return Path.Combine(InstallDir, "MemBall.exe"); } }
    static string UninstallExe { get { return Path.Combine(InstallDir, "uninstall.exe"); } }
    static readonly string StartMenuLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "MemBall.lnk");
    static readonly string DesktopLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "MemBall.lnk");
    const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MemBall";
    static readonly string SetupLog = Path.Combine(Path.GetTempPath(), "MemBall-setup.log");

    // ---------- the signed-in user ----------
    // Setup runs elevated. When a standard user approves the UAC prompt with another account's password, the
    // elevated account is not the person at the keyboard: the logon task and the user data belong to the latter.

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool WTSQuerySessionInformation(IntPtr server, int session, int infoClass, out IntPtr buffer, out int bytes);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);

    static string SessionInfo(int infoClass)
    {
        IntPtr buf; int n;
        if (!WTSQuerySessionInformation(IntPtr.Zero, -1, infoClass, out buf, out n)) return null; // this server, this session
        try { return Marshal.PtrToStringUni(buf); }
        finally { WTSFreeMemory(buf); }
    }

    // DOMAIN\name of the user signed in to this session, or null if it cannot be read.
    public static string SessionUser()
    {
        string name = SessionInfo(5), domain = SessionInfo(7); // WTSUserName, WTSDomainName
        if (string.IsNullOrEmpty(name)) return null;
        return string.IsNullOrEmpty(domain) ? name : domain + "\\" + name;
    }

    // %LOCALAPPDATA%\MemBall of the signed-in user (through the profile list), falling back to this account's.
    static string UserData()
    {
        string user = SessionUser();
        if (user != null)
        {
            try
            {
                string sid = new System.Security.Principal.NTAccount(user).Translate(typeof(System.Security.Principal.SecurityIdentifier)).Value;
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + sid))
                {
                    string profile = k == null ? null : k.GetValue("ProfileImagePath") as string;
                    if (!string.IsNullOrEmpty(profile)) return Path.Combine(Environment.ExpandEnvironmentVariables(profile), @"AppData\Local\MemBall");
                }
            }
            catch (Exception ex) { LogSetup("profile of " + user + " not found, using this account's: " + ex.Message); }
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MemBall");
    }

    public static void LogSetup(string text)
    {
        try { File.AppendAllText(SetupLog, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + Version + "  " + text + "\r\n"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static bool AlreadyInstalled() { return InstalledDir() != null; }

    // ---------- install location ----------

    // The folder MemBall is installed in now (registry first, then the default folder); null when not installed.
    public static string InstalledDir()
    {
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(UninstallKey))
            {
                string loc = k == null ? null : k.GetValue("InstallLocation") as string;
                if (!string.IsNullOrEmpty(loc) && File.Exists(Path.Combine(loc, "MemBall.exe"))) return loc;
            }
        }
        catch (Exception ex) { LogSetup("reading " + UninstallKey + " failed: " + ex.Message); }
        if (File.Exists(Path.Combine(DefaultInstallDir, "MemBall.exe"))) return DefaultInstallDir;
        return null;
    }

    // Uninstall runs as uninstall.exe inside the install folder (or from Setup.exe): find the folder it belongs to.
    static string UninstallDir()
    {
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(UninstallKey))
            {
                string loc = k == null ? null : k.GetValue("InstallLocation") as string;
                if (!string.IsNullOrEmpty(loc)) return loc.TrimEnd('\\');
            }
        }
        catch (Exception ex) { LogSetup("reading " + UninstallKey + " failed: " + ex.Message); }
        string here = Path.GetDirectoryName(Application.ExecutablePath);
        if (string.Equals(Path.GetFileName(Application.ExecutablePath), "uninstall.exe", StringComparison.OrdinalIgnoreCase) ||
            File.Exists(Path.Combine(here, "MemBall.exe")))
            return here;
        return DefaultInstallDir;
    }

    // The folder typed or browsed to in the wizard: trimmed, absolute, and not a drive root.
    public static string CleanDir(string dir)
    {
        dir = (dir ?? "").Trim().Trim('"');
        if (dir.Length == 0) throw new ArgumentException(Lang.T("setup.dirEmpty"));
        try { dir = Path.GetFullPath(dir); }
        catch (Exception ex)
        {
            if (ex is ArgumentException || ex is NotSupportedException || ex is IOException || ex is System.Security.SecurityException)
                throw new ArgumentException(Lang.T("setup.dirInvalid", dir));
            throw;
        }
        string root = Path.GetPathRoot(dir) ?? "";
        if (string.Equals(dir.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(Lang.T("setup.dirRoot"));
        return dir.TrimEnd('\\');
    }

    // ---------- install ----------

    public static void Install(bool autostart, bool desktopShortcut, string dir)
    {
        InstallDir = CleanDir(dir);
        StopMemBall();
        Directory.CreateDirectory(InstallDir);
        Extract("MemBall.exe", AppExe);
        Extract("LICENSE", Path.Combine(InstallDir, "LICENSE.txt"));
        // The uninstaller is this program itself, kept next to MemBall.exe.
        if (!string.Equals(Path.GetFullPath(Application.ExecutablePath), UninstallExe, StringComparison.OrdinalIgnoreCase))
            Retry(delegate { File.Copy(Application.ExecutablePath, UninstallExe, true); });

        CreateShortcut(StartMenuLink, AppExe);
        if (desktopShortcut) CreateShortcut(DesktopLink, AppExe);
        else if (File.Exists(DesktopLink)) File.Delete(DesktopLink);

        using (RegistryKey k = Registry.LocalMachine.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", "MemBall");
            k.SetValue("DisplayVersion", Version);
            k.SetValue("Publisher", "yydsyin");
            k.SetValue("DisplayIcon", AppExe);
            k.SetValue("InstallLocation", InstallDir);
            k.SetValue("UninstallString", "\"" + UninstallExe + "\" /uninstall");
            k.SetValue("QuietUninstallString", "\"" + UninstallExe + "\" /uninstall /quiet");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("EstimatedSize", (int)((new FileInfo(AppExe).Length + new FileInfo(UninstallExe).Length) / 1024), RegistryValueKind.DWord);
        }

        // MemBall.exe owns the logon-task definition; let it create or remove the task, for the signed-in user.
        string user = SessionUser();
        string err;
        int rc = RunWait(AppExe, autostart ? "--autostart on" + (user != null ? " \"" + user + "\"" : "") : "--autostart off", out err);
        if (rc != 0)
            throw new Exception("autostart " + (autostart ? "on" : "off") + " (exit " + rc + ")" + (string.IsNullOrEmpty(err) ? "" : ": " + err.Trim()));
    }

    // Through the logon task when there is one, so it runs exactly as it will at every logon.
    // Without a task, MemBall is started directly; when the UAC prompt was approved with another account, through
    // Explorer, so it runs as the signed-in user rather than as the account that approved the installation.
    public static void Launch()
    {
        string err;
        int rc = RunWait("schtasks.exe", "/run /tn MemBall", out err);
        if (rc == 0) return;
        if (TaskExists()) LogSetup("schtasks /run failed (exit " + rc + "): " + err.Trim() + "; starting MemBall directly");
        string user = SessionUser();
        if (user != null && !string.Equals(user, System.Security.Principal.WindowsIdentity.GetCurrent().Name, StringComparison.OrdinalIgnoreCase))
            Process.Start("explorer.exe", "\"" + AppExe + "\"");
        else Process.Start(AppExe);
    }

    // ---------- uninstall ----------

    public static void Uninstall(bool deleteUserData)
    {
        StopMemBall();
        // Remove the logon task first, and stop if it is still there: deleting the files anyway would leave an
        // elevated task that fails silently at every logon.
        string err;
        int rc = File.Exists(AppExe) ? RunWait(AppExe, "--autostart off", out err) : RunWait("schtasks.exe", "/delete /tn MemBall /f", out err);
        if (rc != 0 && TaskExists())
            throw new Exception("the logon task could not be removed (exit " + rc + ")" + (string.IsNullOrEmpty(err) ? "" : ": " + err.Trim()));
        foreach (string link in new[] { StartMenuLink, DesktopLink })
            if (File.Exists(link)) File.Delete(link);
        Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false);
        string data = UserData();
        if (deleteUserData && Directory.Exists(data)) Directory.Delete(data, true);
        uninstalled = true;
    }

    static bool uninstalled;

    // The folder holds this running uninstall.exe, so it is removed by a helper started as we exit, which keeps
    // retrying for a minute until the file is no longer in use.
    public static void RemoveFolderOnExit()
    {
        if (!uninstalled) return;
        string dir = InstallDir.TrimEnd('\\');
        ProcessStartInfo psi = new ProcessStartInfo("cmd.exe",
            // The "if" goes last: cmd would otherwise treat the rest of the line as part of the "if" and skip the wait.
            "/c for /l %i in (1,1,30) do (rmdir /s /q \"" + dir + "\" 2>nul & ping -n 3 127.0.0.1 >nul & if not exist \"" + dir + "\" exit /b 0)");
        psi.CreateNoWindow = true;
        psi.UseShellExecute = false;
        psi.WorkingDirectory = Path.GetTempPath();
        try { Process.Start(psi); }
        catch (Exception ex) { LogSetup("could not start removing " + dir + ": " + ex.Message); }
    }

    // ---------- helpers ----------

    static void StopMemBall()
    {
        foreach (Process p in Process.GetProcessesByName("MemBall"))
        {
            try { p.Kill(); p.WaitForExit(5000); } catch { }
            p.Dispose();
        }
    }

    static void Extract(string resource, string path)
    {
        Retry(delegate
        {
            using (Stream src = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            using (FileStream dst = File.Create(path))
                src.CopyTo(dst);
        });
    }

    // A just-killed MemBall.exe can stay locked for a moment.
    static void Retry(MethodInvoker action)
    {
        for (int i = 0; ; i++)
        {
            try { action(); return; }
            catch (IOException) { if (i >= 20) throw; System.Threading.Thread.Sleep(250); }
            catch (UnauthorizedAccessException) { if (i >= 20) throw; System.Threading.Thread.Sleep(250); }
        }
    }

    public static bool TaskExists() { string err; return RunWait("schtasks.exe", "/query /tn MemBall", out err) == 0; }

    // Exit code (-1 after a 30 s timeout) and whatever the program wrote to stderr.
    static int RunWait(string exe, string args, out string err)
    {
        ProcessStartInfo psi = new ProcessStartInfo(exe, args);
        psi.CreateNoWindow = true;
        psi.UseShellExecute = false;
        psi.RedirectStandardError = true;
        psi.RedirectStandardOutput = true;
        using (Process p = Process.Start(psi))
        {
            System.Threading.Tasks.Task<string> e = p.StandardError.ReadToEndAsync();
            System.Threading.Tasks.Task<string> o = p.StandardOutput.ReadToEndAsync(); // drained so a chatty child cannot block
            bool done = p.WaitForExit(30000);
            err = e.Wait(1000) ? e.Result : "";
            o.Wait(1000);
            if (!done) { err = "timed out after 30 s. " + err; return -1; }
            return p.ExitCode;
        }
    }

    static void CreateShortcut(string link, string target)
    {
        Type t = Type.GetTypeFromProgID("WScript.Shell");
        object shell = Activator.CreateInstance(t);
        object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
        try
        {
            Type st = sc.GetType();
            st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
            st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(target) });
            st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
            st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "MemBall" });
            st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
        }
        finally
        {
            Marshal.FinalReleaseComObject(sc);
            Marshal.FinalReleaseComObject(shell);
        }
    }

    public static string LicenseText()
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("LICENSE"))
        using (StreamReader r = new StreamReader(s))
            return r.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n");
    }

    // ---------- entry point ----------

    [STAThread]
    static void Main(string[] args)
    {
        Lang.Code = Lang.Resolve("auto");
        Application.EnableVisualStyles();
        bool uninstall = Array.IndexOf(args, "/uninstall") >= 0;
        bool quiet = Array.IndexOf(args, "/quiet") >= 0;
        bool update = Array.IndexOf(args, "/update") >= 0;

        if (args.Length >= 2 && args[0] == "--render")
        {
            // Dev aid: --render <png> [zh|en|fr] [uninstall] draws a window to an image (needs a build without the admin manifest).
            if (args.Length >= 3) Lang.Code = Lang.Resolve(args[2]);
            using (Form f = args.Length >= 4 ? (Form)new UninstallForm() : new SetupForm())
                RenderForm(f, args[1]);
            return;
        }

        // Quiet runs show nothing, so their failures go to %TEMP%\MemBall-setup.log (as do the others).
        if (uninstall)
        {
            InstallDir = UninstallDir();
            if (quiet) { try { Uninstall(false); } catch (Exception ex) { LogSetup("quiet uninstall failed: " + ex); Environment.Exit(1); } }
            else Application.Run(new UninstallForm());
            RemoveFolderOnExit();
        }
        else if (update)
        {
            // Started by MemBall's updater: keep the user's choices, install, start MemBall again. MemBall was
            // stopped for the update, so it is started again even if a later install step failed.
            Exception failure = null;
            bool installed = false;
            try { Install(TaskExists(), File.Exists(DesktopLink), InstalledDir() ?? DefaultInstallDir); installed = true; }
            catch (Exception ex) { failure = ex; }
            if (File.Exists(AppExe))
            {
                try { Launch(); }
                catch (Exception ex) { if (failure == null) failure = ex; }
            }
            if (failure != null)
            {
                LogSetup((installed ? "update installed, starting failed: " : "update failed: ") + failure);
                MessageBox.Show(Lang.T(installed ? "setup.runFailed" : "setup.failed", failure.Message), "MemBall", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Environment.Exit(1);
            }
        }
        else
        {
            if (quiet) { try { Install(true, false, DefaultInstallDir); } catch (Exception ex) { LogSetup("quiet install failed: " + ex); Environment.Exit(1); } return; }
            Application.Run(new SetupForm());
        }
    }

    static void RenderForm(Form f, string path)
    {
        f.StartPosition = FormStartPosition.Manual;
        f.Location = new Point(-4000, -4000);
        f.Show();
        Application.DoEvents();
        using (Bitmap bmp = new Bitmap(f.Width, f.Height))
        {
            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}

// Shared look for the two small windows.
class SetupWindow : Form
{
    protected readonly float f;
    protected readonly TableLayoutPanel body = new TableLayoutPanel();

    protected int P(int v) { return (int)Math.Round(v * f); }

    protected SetupWindow(string title)
    {
        using (Graphics g = CreateGraphics()) f = g.DpiX / 96f;
        Text = title;
        Font = new Font("Microsoft YaHei UI", 9f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        body.ColumnCount = 1;
        body.AutoSize = true;
        body.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        body.Padding = new Padding(P(20), P(16), P(20), P(14));
        Controls.Add(body);
    }

    protected Label AddLabel(string text, bool bold, Color color)
    {
        Label l = new Label();
        l.Text = text;
        l.AutoSize = true;
        l.MaximumSize = new Size(P(380), 0);
        l.Margin = new Padding(0, P(3), 0, P(3));
        if (bold) l.Font = new Font(Font.FontFamily, 12f, FontStyle.Bold);
        if (color != Color.Empty) l.ForeColor = color;
        body.Controls.Add(l);
        return l;
    }

    protected CheckBox AddCheck(string text, bool on)
    {
        CheckBox c = new CheckBox();
        c.Text = text;
        c.Checked = on;
        c.AutoSize = true;
        c.Margin = new Padding(0, P(3), 0, P(3));
        body.Controls.Add(c);
        return c;
    }

    protected Button MakeButton(string text)
    {
        Button b = new Button();
        b.Text = text;
        b.AutoSize = true;
        b.MinimumSize = new Size(P(88), 0);
        b.Padding = new Padding(P(6), P(2), P(6), P(2));
        return b;
    }

    protected void AddButtons(params Button[] buttons)
    {
        FlowLayoutPanel p = new FlowLayoutPanel();
        p.FlowDirection = FlowDirection.RightToLeft;
        p.AutoSize = true;
        p.Dock = DockStyle.Fill;
        p.Margin = new Padding(0, P(14), 0, 0);
        for (int i = buttons.Length - 1; i >= 0; i--) p.Controls.Add(buttons[i]);
        body.Controls.Add(p);
    }
}

class SetupForm : SetupWindow
{
    readonly CheckBox autoBox, desktopBox, runBox;
    readonly Label status;
    readonly Button install, cancel, browse;
    readonly TextBox dirBox;
    readonly bool fixedDir; // updating an existing install: the folder cannot be changed
    bool finished;

    public SetupForm() : base(Lang.T("setup.title", Setup.Version))
    {
        string installed = Setup.InstalledDir();
        fixedDir = installed != null;
        AddLabel(Lang.T(fixedDir ? "setup.update" : "setup.header", Setup.Version), true, Color.Empty);
        AddLabel(Lang.T("setup.desc"), false, Color.Empty);

        // Install folder: editable for a fresh install, fixed to the folder in use when updating.
        FlowLayoutPanel locRow = new FlowLayoutPanel();
        locRow.AutoSize = true;
        locRow.WrapContents = false;
        locRow.Margin = new Padding(0, P(8), 0, P(4));
        Label locCap = new Label();
        locCap.Text = Lang.T("setup.location");
        locCap.AutoSize = true;
        locCap.Margin = new Padding(0, P(6), P(6), 0);
        dirBox = new TextBox();
        dirBox.Text = installed ?? Setup.DefaultInstallDir;
        dirBox.Width = P(230);
        dirBox.Enabled = !fixedDir;
        dirBox.Margin = new Padding(0, P(3), P(4), 0);
        browse = MakeButton(Lang.T("setup.browse"));
        browse.Enabled = !fixedDir;
        browse.Margin = new Padding(0);
        browse.Click += delegate { BrowseDir(); };
        locRow.Controls.Add(locCap);
        locRow.Controls.Add(dirBox);
        locRow.Controls.Add(browse);
        body.Controls.Add(locRow);

        autoBox = AddCheck(Lang.T("set.autostart"), true);
        desktopBox = AddCheck(Lang.T("setup.desktop"), false);
        runBox = AddCheck(Lang.T("setup.run"), true);

        // "By clicking Install you accept the [license]"
        FlowLayoutPanel agree = new FlowLayoutPanel();
        agree.AutoSize = true;
        agree.WrapContents = false;
        agree.Margin = new Padding(0, P(10), 0, 0);
        Label pre = new Label();
        pre.Text = Lang.T("setup.agree");
        pre.AutoSize = true;
        pre.Margin = new Padding(0);
        LinkLabel link = new LinkLabel();
        link.Text = Lang.T("setup.license");
        link.AutoSize = true;
        link.Margin = new Padding(P(3), 0, 0, 0);
        link.LinkClicked += delegate { ShowLicense(); };
        agree.Controls.Add(pre);
        agree.Controls.Add(link);
        body.Controls.Add(agree);

        status = AddLabel("", false, SystemColors.GrayText);
        status.Visible = false;

        install = MakeButton(Lang.T("setup.install"));
        cancel = MakeButton(Lang.T("set.cancel"));
        install.Click += delegate { OnInstall(); };
        cancel.Click += delegate { Close(); };
        AcceptButton = install;
        CancelButton = cancel;
        AddButtons(install, cancel);
    }

    void BrowseDir()
    {
        using (FolderBrowserDialog d = new FolderBrowserDialog())
        {
            d.Description = Lang.T("setup.chooseDir");
            d.ShowNewFolderButton = true;
            string cur = dirBox.Text.Trim();
            if (cur.Length > 0 && Directory.Exists(cur)) d.SelectedPath = cur;
            if (d.ShowDialog(this) == DialogResult.OK) dirBox.Text = d.SelectedPath;
        }
    }

    void OnInstall()
    {
        if (finished)
        {
            if (runBox.Checked)
            {
                try { Setup.Launch(); }
                catch (Exception ex)
                {
                    Setup.LogSetup("starting MemBall failed: " + ex);
                    MessageBox.Show(this, Lang.T("setup.runFailed", ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            Close();
            return;
        }
        string dir;
        try { dir = Setup.CleanDir(dirBox.Text); }
        catch (ArgumentException ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            dirBox.Focus();
            return;
        }
        install.Enabled = cancel.Enabled = autoBox.Enabled = desktopBox.Enabled = dirBox.Enabled = browse.Enabled = false;
        status.Text = Lang.T("setup.installing");
        status.Visible = true;
        Cursor = Cursors.WaitCursor;
        Application.DoEvents();
        try
        {
            Setup.Install(autoBox.Checked, desktopBox.Checked, dir);
            finished = true;
            status.Text = Lang.T("setup.done");
            status.ForeColor = Color.FromArgb(0, 128, 72);
            install.Text = Lang.T("setup.finish");
            install.Enabled = true;
            cancel.Visible = false;
        }
        catch (Exception ex)
        {
            Setup.LogSetup("install failed: " + ex);
            status.Visible = false;
            MessageBox.Show(this, Lang.T("setup.failed", ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            install.Enabled = cancel.Enabled = autoBox.Enabled = desktopBox.Enabled = true;
            dirBox.Enabled = browse.Enabled = !fixedDir;
        }
        finally { Cursor = Cursors.Default; }
    }

    void ShowLicense()
    {
        using (Form f = new Form())
        {
            f.Text = Lang.T("setup.licenseTitle");
            f.Font = Font;
            f.Icon = Icon;
            f.StartPosition = FormStartPosition.CenterParent;
            f.MinimizeBox = false;
            f.ClientSize = new Size(P(560), P(420));
            TextBox t = new TextBox();
            t.Multiline = true;
            t.ReadOnly = true;
            t.ScrollBars = ScrollBars.Vertical;
            t.Dock = DockStyle.Fill;
            t.Text = Setup.LicenseText();
            t.Select(0, 0);
            f.Controls.Add(t);
            f.ShowDialog(this);
        }
    }
}

class UninstallForm : SetupWindow
{
    readonly CheckBox dataBox;
    readonly Button go, cancel;
    bool finished;

    public UninstallForm() : base(Lang.T("uninst.title"))
    {
        AddLabel(Lang.T("uninst.confirm"), true, Color.Empty);
        dataBox = AddCheck(Lang.T("uninst.data"), false);
        dataBox.Margin = new Padding(0, P(10), 0, P(3));
        go = MakeButton(Lang.T("uninst.button"));
        cancel = MakeButton(Lang.T("set.cancel"));
        go.Click += delegate { OnUninstall(); };
        cancel.Click += delegate { Close(); };
        CancelButton = cancel;
        AddButtons(go, cancel);
    }

    void OnUninstall()
    {
        if (finished) { Close(); return; }
        go.Enabled = cancel.Enabled = dataBox.Enabled = false;
        Cursor = Cursors.WaitCursor;
        Application.DoEvents();
        try
        {
            Setup.Uninstall(dataBox.Checked);
            finished = true;
            Cursor = Cursors.Default;
            MessageBox.Show(this, Lang.T("uninst.done"), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }
        catch (Exception ex)
        {
            Setup.LogSetup("uninstall failed: " + ex);
            Cursor = Cursors.Default;
            MessageBox.Show(this, Lang.T("uninst.failed", ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            go.Enabled = cancel.Enabled = dataBox.Enabled = true;
        }
    }
}
