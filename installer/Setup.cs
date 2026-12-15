using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;
using AstralPartySimpleStats;
[assembly: AssemblyTitle("AstralPartySimpleStats Setup")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
internal static class Installer
{
    internal const string Dll = "AstralPartySimpleStats.dll";
    internal const string PluginFolder = "AstralPartySimpleStats";
    internal static string Hash(byte[] data) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(data)).Replace("-", ""); }
    internal static byte[] Payload() { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Dll)) using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); } }
    internal static string Normalize(string path) { path = Path.GetFullPath(path.Trim().Trim('"')); return Directory.Exists(Path.Combine(path, "8vJXnINT")) ? Path.Combine(path, "8vJXnINT") : path; }
    internal static IEnumerable<string> Discover()
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam" })
        { var value = Registry.GetValue(key, "SteamPath", null) ?? Registry.GetValue(key, "InstallPath", null); if (value != null) roots.Add(value.ToString()); }
        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
        foreach (var d in DriveInfo.GetDrives()) if (d.IsReady && d.DriveType == DriveType.Fixed) roots.Add(Path.Combine(d.Name, "SteamLibrary"));
        foreach (var root in roots.ToArray())
        {
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf)) foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s*\"([^\"]+)\"")) roots.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
        }
        return roots.Select(r => Path.Combine(r, "steamapps", "common", "Astral Party", "8vJXnINT")).Where(r => File.Exists(Path.Combine(r, "AstralParty_INT.exe"))).ToArray();
    }
    static void CheckLinks(string path)
    {
        for (var d = new DirectoryInfo(path); d != null; d = d.Parent)
            if (d.Exists && (d.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException(L.T("error.link") + ": " + d.FullName);
    }
    static IEnumerable<string> FindCopies(string path)
    {
        if (!Directory.Exists(path)) yield break;
        CheckLinks(path);
        foreach (var f in Directory.GetFiles(path, Dll)) { if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0) throw new IOException(L.T("error.link")); yield return f; }
        foreach (var d in Directory.GetDirectories(path)) foreach (var f in FindCopies(d)) yield return f;
    }
    // Only the dedicated legacy backup directory is eligible for removal.
    static void CheckBackupTree(string path)
    {
        CheckLinks(path);
        if (!Directory.Exists(path)) return;
        foreach (var entry in Directory.GetFileSystemEntries(path))
        {
            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException(L.T("error.link") + ": " + entry);
            if ((attributes & FileAttributes.Directory) != 0) CheckBackupTree(entry);
        }
    }
    static void RemoveBackupTree(string path)
    {
        CheckBackupTree(path);
        if (!Directory.Exists(path)) return;
        foreach (var entry in Directory.GetFileSystemEntries(path))
        {
            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException(L.T("error.link") + ": " + entry);
            if ((attributes & FileAttributes.Directory) != 0) RemoveBackupTree(entry);
            else
            {
                if ((attributes & FileAttributes.ReadOnly) != 0) File.SetAttributes(entry, attributes & ~FileAttributes.ReadOnly);
                File.Delete(entry);
            }
        }
        Directory.Delete(path, false);
    }
    internal static string KoreanConfig(string text)
    {
        var newline = text.Contains("\r\n") ? "\r\n" : text.Contains("\n") ? "\n" : Environment.NewLine;
        var section = Regex.Match(text, @"(?im)^[ \t]*\[General\][ \t]*\r?$");
        if (!section.Success) return text + (text.Length > 0 && !text.EndsWith("\n") ? newline : "") + "[General]" + newline + "Language = ko" + newline;
        var start = section.Index + section.Length;
        var next = Regex.Match(text.Substring(start), @"(?m)^[ \t]*\[");
        var end = next.Success ? start + next.Index : text.Length;
        var body = text.Substring(start, end - start);
        var key = new Regex(@"(?im)^([ \t]*Language[ \t]*=[ \t]*)[^\r\n]*");
        if (key.IsMatch(body)) body = key.Replace(body, "${1}ko");
        else body += (body.Length > 0 && body.EndsWith("\n") ? "" : newline) + "Language = ko" + newline;
        return text.Substring(0, start) + body + text.Substring(end);
    }
    internal static string Install(string folder, byte[] payload, string expectedHash, Func<bool> running, string installLanguage = null)
    {
        var root = Normalize(folder);
        CheckLinks(root);
        if (!File.Exists(Path.Combine(root, "AstralParty_INT.exe"))) throw new IOException(L.T("error.folder"));
        var core = Path.Combine(root, "BepInEx", "core");
        if (!File.Exists(Path.Combine(core, "BepInEx.Core.dll")) || !File.Exists(Path.Combine(core, "BepInEx.Unity.IL2CPP.dll"))) throw new IOException(L.T("error.bep"));
        if (AssemblyName.GetAssemblyName(Path.Combine(core, "BepInEx.Core.dll")).Version.Major != 6) throw new IOException(L.T("error.version"));
        if (!File.Exists(Path.Combine(root, "BepInEx", "interop", "Il2Cppmscorlib.dll"))) throw new IOException(L.T("error.first"));
        if (running()) throw new IOException(L.T("error.running"));
        if (Hash(payload) != expectedHash) throw new IOException(L.T("error.hash"));
        var plugins = Path.Combine(root, "BepInEx", "plugins");
        CheckLinks(plugins);
        var pluginFolder = Path.Combine(plugins, PluginFolder);
        CheckLinks(pluginFolder);
        var target = Path.Combine(pluginFolder, Dll);
        var copies = FindCopies(plugins).ToArray();
        var backup = Path.Combine(root, "AstralPartySimpleStats-backups");
        CheckBackupTree(backup);
        var config = Path.Combine(root, "BepInEx", "config", "astral-party.simple-stats.cfg");
        var setKorean = installLanguage == "ko";
        var configExisted = File.Exists(config);
        byte[] originalConfig = null;
        if (setKorean)
        {
            CheckLinks(Path.GetDirectoryName(config));
            if (configExisted)
            {
                if ((File.GetAttributes(config) & FileAttributes.ReparsePoint) != 0) throw new IOException(L.T("error.link"));
                originalConfig = File.ReadAllBytes(config);
            }
        }
        // Keep rollback data only in process memory, not on disk.
        var saved = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in copies) saved.Add(f, File.ReadAllBytes(f));
        Directory.CreateDirectory(pluginFolder);
        var temp = Path.Combine(pluginFolder, Guid.NewGuid().ToString("N") + ".tmp");
        bool committed = false;
        bool configCommitted = false;
        var configTemp = config + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, payload);
            var name = AssemblyName.GetAssemblyName(temp);
            if (name.Name != "AstralPartySimpleStats" || name.Version != new Version(1, 1, 0, 0)) throw new IOException(L.T("error.plugin"));
            if (running()) throw new IOException(L.T("error.running"));
            if (File.Exists(target)) File.Replace(temp, target, null); else File.Move(temp, target);
            committed = true;
            foreach (var f in copies) if (!string.Equals(f, target, StringComparison.OrdinalIgnoreCase)) File.Delete(f);
            if (Hash(File.ReadAllBytes(target)) != expectedHash) throw new IOException(L.T("error.verify"));
            if (setKorean)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(config));
                File.WriteAllText(configTemp, KoreanConfig(configExisted ? File.ReadAllText(config) : ""), new System.Text.UTF8Encoding(false));
                if (configExisted) File.Replace(configTemp, config, null); else File.Move(configTemp, config);
                configCommitted = true;
            }
        }
        catch
        {
            if (configCommitted) { if (configExisted) File.WriteAllBytes(config, originalConfig); else File.Delete(config); }
            if (committed) { if (saved.ContainsKey(target)) File.WriteAllBytes(target, saved[target]); else File.Delete(target); foreach (var pair in saved) if (!File.Exists(pair.Key)) File.WriteAllBytes(pair.Key, pair.Value); }
            throw;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); if (File.Exists(configTemp)) File.Delete(configTemp); }
        // Delete historical backups only after the new installation succeeds.
        try { RemoveBackupTree(backup); }
        catch (Exception ex) { throw new IOException(L.T("error.cleanup") + ": " + backup, ex); }
        return L.T("done") + ": " + target;
    }
}
internal sealed class SetupForm : Form
{
    readonly TextBox folder = new TextBox();
    readonly Button install = new Button();
    readonly Button browse = new Button();
    readonly ComboBox language = new ComboBox();
    readonly Label intro = new Label();
    readonly Label hint = new Label();
    public SetupForm()
    {
        L.Configure("Auto");
        ClientSize = new Size(660, 305); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen; Font = new Font("Segoe UI", 10);
        language.DropDownStyle = ComboBoxStyle.DropDownList; language.SetBounds(440, 14, 200, 28);
        language.Items.AddRange(L.Names); language.SelectedIndex = Array.IndexOf(L.Codes, L.Language); Controls.Add(language);
        language.SelectedIndexChanged += delegate { L.Language = L.Codes[language.SelectedIndex]; RefreshLanguage(); };
        intro.SetBounds(18, 60, 622, 62); Controls.Add(intro);
        folder.SetBounds(18, 133, 510, 28); Controls.Add(folder);
        browse.SetBounds(535, 131, 105, 32); Controls.Add(browse);
        browse.Click += delegate { using (var dialog = new FolderBrowserDialog { Description = L.T("folder.hint"), SelectedPath = folder.Text }) if (dialog.ShowDialog() == DialogResult.OK) folder.Text = Installer.Normalize(dialog.SelectedPath); };
        hint.SetBounds(18, 177, 622, 56); Controls.Add(hint);
        install.SetBounds(410, 250, 230, 38); Controls.Add(install);
        install.Click += delegate
        {
            install.Enabled = false;
            try { var result = Installer.Install(folder.Text, Installer.Payload(), PayloadInfo.Hash, () => Process.GetProcessesByName("AstralParty_INT").Length > 0, L.Language); MessageBox.Show(this, result, "1.1.0 " + L.T("done"), MessageBoxButtons.OK, MessageBoxIcon.Information); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message + (ex is UnauthorizedAccessException ? "\r\n" + L.T("error.admin") : ""), L.T("check"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { install.Enabled = true; }
        };
        RefreshLanguage();
        try { folder.Text = Installer.Discover().FirstOrDefault() ?? ""; } catch { folder.Text = ""; }
    }
    void RefreshLanguage()
    {
        Text = "AstralPartySimpleStats 1.1.0 - " + L.T("setup");
        intro.Text = L.T("intro"); hint.Text = L.T("cleanup.hint"); browse.Text = L.T("browse"); install.Text = L.T("install");
        var family = L.Language == "ko" ? "Malgun Gothic" : L.Language == "ja" ? "Yu Gothic UI" : L.Language == "zh-CN" ? "Microsoft YaHei UI" : L.Language == "zh-TW" ? "Microsoft JhengHei UI" : "Segoe UI";
        var previous = Font; Font = new Font(family, 10); previous.Dispose();
    }
    [STAThread] static void Main() { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new SetupForm()); }
}
