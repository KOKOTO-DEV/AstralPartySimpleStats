using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using AstralPartySimpleStats;
internal static class InstallerTests
{
    static int checks;
    static void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; Console.WriteLine("PASS " + name); }
    static void Reject(Action action, string name) { bool rejected = false; try { action(); } catch (IOException) { rejected = true; } Check(rejected, name); }
    [STAThread] static void Main()
    {
        var root = Path.Combine(Path.GetTempPath(), "AstralStatsInstallerTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var data = Installer.Payload();
            Reject(() => Installer.Install(root, data, PayloadInfo.Hash, () => false), "invalid game folder rejected");
            File.WriteAllText(Path.Combine(root, "AstralParty_INT.exe"), "fixture");
            Reject(() => Installer.Install(root, data, PayloadInfo.Hash, () => false), "missing BepInEx rejected");
            var core = Path.Combine(root, "BepInEx", "core"); Directory.CreateDirectory(core);
            var asm = AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("BepInEx.Core") { Version = new Version(6, 0, 0, 0) }, AssemblyBuilderAccess.Save, core);
            asm.DefineDynamicModule("BepInEx.Core", "BepInEx.Core.dll"); asm.Save("BepInEx.Core.dll");
            File.WriteAllText(Path.Combine(core, "BepInEx.Unity.IL2CPP.dll"), "fixture");
            Reject(() => Installer.Install(root, data, PayloadInfo.Hash, () => false), "first run required");
            var interop = Path.Combine(root, "BepInEx", "interop"); Directory.CreateDirectory(interop); File.WriteAllText(Path.Combine(interop, "Il2Cppmscorlib.dll"), "fixture");
            Reject(() => Installer.Install(root, data, PayloadInfo.Hash, () => true), "running game blocked");
            Reject(() => Installer.Install(root, data, "bad hash", () => false), "bad payload hash blocked");
            var plugins = Path.Combine(root, "BepInEx", "plugins");
            Check(!Directory.Exists(plugins), "rejected installs do not write plugins");
            Installer.Install(root, data, PayloadInfo.Hash, () => false);
            var target = Path.Combine(plugins, "AstralPartySimpleStats", Installer.Dll);
            var flatTarget = Path.Combine(plugins, Installer.Dll);
            Check(!File.Exists(flatTarget), "fresh install does not place DLL directly in plugins");
            var backupRoot = Path.Combine(root, "AstralPartySimpleStats-backups");
            Check(!Directory.Exists(backupRoot), "fresh install creates no backup directory");
            Check(Installer.Hash(File.ReadAllBytes(target)) == PayloadInfo.Hash, "fresh installation hash");
            var config = Path.Combine(root, "BepInEx", "config"); Directory.CreateDirectory(config); var cfg = Path.Combine(config, "astral-party.simple-stats.cfg"); File.WriteAllText(cfg, "keep config");
            File.WriteAllText(target, "old dll");
            File.WriteAllText(flatTarget, "legacy flat dll");
            var unrelatedPlugin = Path.Combine(plugins, "OtherPlugin.dll");
            File.WriteAllText(unrelatedPlugin, "keep plugin");
            var nested = Path.Combine(plugins, "old"); Directory.CreateDirectory(nested); var duplicate = Path.Combine(nested, Installer.Dll); File.WriteAllText(duplicate, "old duplicate");
            var oldBackup = Path.Combine(backupRoot, "old", "config"); Directory.CreateDirectory(oldBackup);
            File.WriteAllText(Path.Combine(oldBackup, Installer.Dll), "old backup dll");
            var oldCfg = Path.Combine(oldBackup, "astral-party.simple-stats.cfg"); File.WriteAllText(oldCfg, "old backup config"); File.SetAttributes(oldCfg, FileAttributes.ReadOnly);
            var other = Path.Combine(root, "Other-backups"); Directory.CreateDirectory(other); File.WriteAllText(Path.Combine(other, "keep.txt"), "keep");
            Installer.Install(root, data, PayloadInfo.Hash, () => false);
            Check(!File.Exists(duplicate), "duplicate plugin removed");
            Check(!File.Exists(flatTarget), "legacy flat DLL removed");
            Check(Installer.Hash(File.ReadAllBytes(target)) == PayloadInfo.Hash, "updated DLL in dedicated plugin folder");
            Check(File.ReadAllText(unrelatedPlugin) == "keep plugin", "unrelated plugin preserved");
            Check(File.ReadAllText(cfg) == "keep config", "configuration preserved");
            Check(!Directory.Exists(backupRoot), "legacy DLL and config backups removed, no new backup created");
            Check(File.ReadAllText(Path.Combine(other, "keep.txt")) == "keep", "unrelated backup folder preserved");
            File.WriteAllText(target, "rollback original"); File.WriteAllText(flatTarget, "rollback flat dll"); File.WriteAllText(duplicate, "locked duplicate"); File.SetAttributes(duplicate, FileAttributes.ReadOnly);
            bool failed = false; try { Installer.Install(root, data, PayloadInfo.Hash, () => false); } catch (UnauthorizedAccessException) { failed = true; }
            Check(failed && File.ReadAllText(target) == "rollback original" && File.ReadAllText(duplicate) == "locked duplicate", "failed update restores previous installation");
            Check(File.ReadAllText(flatTarget) == "rollback flat dll", "failed migration preserves old flat DLL");
            Check(!Directory.Exists(backupRoot), "failed update creates no backup");
            File.SetAttributes(duplicate, FileAttributes.Normal);
            Installer.Install(root, data, PayloadInfo.Hash, () => false);
            Check(AssemblyName.GetAssemblyName(target).Version == new Version(1, 0, 1, 0), "installed version 1.0.1");
            Check(!File.Exists(flatTarget), "successful retry removes old flat DLL");
            File.Delete(cfg);
            Installer.Install(root, data, PayloadInfo.Hash, () => false, "ko");
            Check(File.ReadAllText(cfg).Contains("[General]\r\nLanguage = ko"), "Korean fresh install creates language setting");
            var original = "# keep comments\r\n[General]\r\nEnabled = false\r\nLanguage = Auto\r\n[Diagnostics]\r\nVerboseLogging = true\r\nLanguage = en\r\n";
            File.WriteAllText(cfg, original);
            Installer.Install(root, data, PayloadInfo.Hash, () => false, "ko");
            Check(File.ReadAllText(cfg) == original.Replace("Language = Auto", "Language = ko"), "Korean update changes only General language");
            Check(!Directory.Exists(backupRoot), "Korean configuration update creates no backup");
            foreach (var code in new[] { "en", "ja", "zh-CN", "zh-TW" })
            {
                File.WriteAllText(cfg, original);
                Installer.Install(root, data, PayloadInfo.Hash, () => false, code);
                Check(File.ReadAllText(cfg) == original, "non-Korean setup preserves config " + code);
            }
            Check(Installer.KoreanConfig("[General]\nEnabled = false\n[Other]\nValue = 1\n") == "[General]\nEnabled = false\nLanguage = ko\n[Other]\nValue = 1\n", "missing key inserted in correct section with LF preserved");
            Check(Installer.KoreanConfig("[Other]\nLanguage = en") == "[Other]\nLanguage = en\n[General]\nLanguage = ko\n", "missing General section appended");
            Check(Installer.KoreanConfig("[General]\n# Language = Auto\nLanguage = ja\nLanguage=Auto\n") == "[General]\n# Language = Auto\nLanguage = ko\nLanguage=ko\n", "comments preserved and duplicate keys normalized");
            File.WriteAllText(target, "config failure rollback"); File.WriteAllText(cfg, original); File.SetAttributes(cfg, FileAttributes.ReadOnly);
            failed = false; try { Installer.Install(root, data, PayloadInfo.Hash, () => false, "ko"); } catch (UnauthorizedAccessException) { failed = true; }
            Check(failed && File.ReadAllText(target) == "config failure rollback" && File.ReadAllText(cfg) == original, "config write failure restores plugin and preserves config");
            Check(!Directory.Exists(backupRoot), "failed config update creates no backup");
            File.SetAttributes(cfg, FileAttributes.Normal);
            Console.WriteLine(checks + " installer checks passed.");
            Application.EnableVisualStyles();
            using (var form = new SetupForm())
            {
                var picker = form.Controls.OfType<ComboBox>().Single();
                foreach (var code in L.Codes)
                {
                    picker.SelectedIndex = Array.IndexOf(L.Codes, code);
                    Check(form.Text.EndsWith(L.T("setup")), "installer language switch " + code);
                    foreach (var button in form.Controls.OfType<Button>())
                    {
                        var size = TextRenderer.MeasureText(button.Text, button.Font);
                        Check(size.Width + 12 <= button.Width && size.Height + 6 <= button.Height, "button fits " + code + ": " + button.Text);
                    }
                    foreach (var label in form.Controls.OfType<System.Windows.Forms.Label>())
                    {
                        var size = TextRenderer.MeasureText(label.Text, label.Font, new Size(label.Width, int.MaxValue), TextFormatFlags.WordBreak);
                        Check(size.Height <= label.Height, "label fits " + code);
                    }
                    Reject(() => Installer.Install(Path.Combine(root, "missing"), data, PayloadInfo.Hash, () => false), "invalid folder in " + code);
                }
            }
            Console.WriteLine(checks + " total installer and language/layout checks passed.");
        }
        finally { foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(root, true); }
    }
}
