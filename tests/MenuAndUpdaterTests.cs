using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using RainbowDashDesktop;

internal static class MenuAndUpdaterTests
{
    private static int checks;

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    private static object Field(object target, string name)
    {
        FieldInfo info = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (info == null) throw new Exception("Missing field: " + name);
        return info.GetValue(target);
    }

    private static object Call(object target, string name, params object[] args)
    {
        MethodInfo[] all = target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].Name == name && all[i].GetParameters().Length == args.Length)
                return all[i].Invoke(target, args);
        }
        throw new Exception("Missing method: " + name);
    }

    private static void Pump()
    {
        DispatcherFrame frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { frame.Continue = false; }));
        Dispatcher.PushFrame(frame);
    }

    private static void CollectAllHeaders(ItemsControl container, List<string> headers)
    {
        for (int i = 0; i < container.Items.Count; i++)
        {
            MenuItem item = container.Items[i] as MenuItem;
            if (item == null) continue;
            string text = item.Header as string;
            if (!String.IsNullOrEmpty(text)) headers.Add(text);
            if (item.Items.Count > 0) CollectAllHeaders(item, headers);
        }
    }

    private static void TestUpdaterLogic(string repoRoot)
    {
        string foundFromRoot = ProjectUpdateChecker.FindProjectRoot(repoRoot);
        Check(String.Equals(foundFromRoot, repoRoot, StringComparison.OrdinalIgnoreCase),
            "FindProjectRoot locates project root directly.");
        string foundFromSub = ProjectUpdateChecker.FindProjectRoot(Path.Combine(repoRoot, "src"));
        Check(String.Equals(foundFromSub, repoRoot, StringComparison.OrdinalIgnoreCase),
            "FindProjectRoot locates project root from nested src directory.");

        string tempRoot = Path.Combine(Path.GetTempPath(), "RainbowDashUpdaterTest-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempRoot);
            Check(ProjectUpdateChecker.FindProjectRoot(tempRoot) == null,
                "FindProjectRoot returns null for a non-project directory.");

            string fakeProject = Path.Combine(tempRoot, "fake-repo");
            Directory.CreateDirectory(Path.Combine(fakeProject, "src"));
            Directory.CreateDirectory(Path.Combine(fakeProject, "assets"));
            string buildFile = Path.Combine(fakeProject, "build.ps1");
            string csFile = Path.Combine(fakeProject, "src", "Sample.cs");
            string manifestFile = Path.Combine(fakeProject, "assets", "presentation.json");
            File.WriteAllText(buildFile, "Write-Output 'ok'");
            File.WriteAllText(csFile, "class Sample {}");
            File.WriteAllText(manifestFile, "{}");

            DateTime baseUtc = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(buildFile, baseUtc.AddMinutes(-5));
            File.SetLastWriteTimeUtc(csFile, baseUtc.AddMinutes(-1));
            File.SetLastWriteTimeUtc(manifestFile, baseUtc.AddMinutes(-2));

            string[] noneNewer = ProjectUpdateChecker.CollectNewerProjectFiles(fakeProject, baseUtc);
            Check(noneNewer.Length == 0, "CollectNewerProjectFiles ignores files older than running executable.");

            File.SetLastWriteTimeUtc(csFile, baseUtc.AddSeconds(15));
            File.SetLastWriteTimeUtc(manifestFile, baseUtc.AddSeconds(20));
            string[] detected = ProjectUpdateChecker.CollectNewerProjectFiles(fakeProject, baseUtc);
            Check(detected.Length == 2 && detected.Contains("src/Sample.cs") && detected.Contains("assets/presentation.json"),
                "CollectNewerProjectFiles detects modified source and presentation files.");

            ProjectUpdateReport missing = ProjectUpdateChecker.Evaluate(null, "", baseUtc, null, null, null, null, false, null, false, null, 0, null);
            Check(missing.Status == ProjectUpdateStatus.NotAProjectDirectory && !missing.ShouldPullRemote,
                "Missing project root reports NotAProjectDirectory.");

            ProjectUpdateReport upToDate = ProjectUpdateChecker.Evaluate(fakeProject, "RainbowDash.exe", baseUtc,
                "main", "2f1fe3e", "smooth frames", baseUtc.AddMinutes(-3), false, new string[0], true, "", 0, new string[0]);
            Check(upToDate.Status == ProjectUpdateStatus.UpToDate && !upToDate.ShouldPullRemote &&
                upToDate.FormatSummary().Contains("已是最新版本") && upToDate.FormatSummary().Contains("2f1fe3e"),
                "UpToDate evaluation formats branch, hash, and up-to-date message.");

            string fakeExe = Path.Combine(fakeProject, "RainbowDash.exe");
            File.WriteAllBytes(fakeExe, new byte[] { 1, 2, 3 });
            File.SetLastWriteTimeUtc(fakeExe, baseUtc.AddMinutes(5));
            ProjectUpdateReport zipReport = ProjectUpdateChecker.Check(fakeProject, fakeExe);
            string zipSummary = zipReport.FormatSummary();
            Check(zipReport.Status == ProjectUpdateStatus.UpToDate && !zipReport.RemoteChecked &&
                !String.IsNullOrEmpty(zipReport.RemoteError) && !zipSummary.Contains("已是最新版本") &&
                zipSummary.Contains("未检查远程更新"),
                "Download-ZIP project without .git explains remote check was skipped instead of falsely claiming up-to-date: " + zipSummary);

            string appManifest = Path.Combine(fakeProject, "RainbowDash.manifest");
            File.WriteAllText(appManifest, "<assembly />");
            File.SetLastWriteTimeUtc(appManifest, baseUtc.AddMinutes(6));
            ProjectUpdateReport zipNewManifest = ProjectUpdateChecker.Check(fakeProject, fakeExe);
            Check(zipNewManifest.Status == ProjectUpdateStatus.LocalBuildAvailable && !zipNewManifest.ShouldPullRemote &&
                zipNewManifest.ModifiedLocalFiles.SequenceEqual(new string[] { "RainbowDash.manifest" }),
                "A newer Windows manifest alone offers a local rebuild in a ZIP project: " + zipNewManifest.FormatSummary());

            ProjectUpdateReport uncheckedLocal = ProjectUpdateChecker.Evaluate(fakeProject, fakeExe, baseUtc,
                "", "", "", null, false, new string[0], false, "未检测到 Git", 0, new string[0]);
            string uncheckedSummary = uncheckedLocal.FormatSummary();
            Check(!uncheckedSummary.Contains("已是最新版本") && uncheckedSummary.Contains("未检查远程更新") && uncheckedSummary.Contains("未检测到 Git"),
                "Unchecked remote update reports local parity with remote warning instead of latest version: " + uncheckedSummary);

            ProjectUpdateReport localModified = ProjectUpdateChecker.Evaluate(fakeProject, "RainbowDash.exe", baseUtc,
                "main", "2f1fe3e", "smooth frames", baseUtc.AddMinutes(-3), true, detected, true, "", 0, new string[0]);
            Check(localModified.Status == ProjectUpdateStatus.LocalBuildAvailable && !localModified.ShouldPullRemote &&
                localModified.FormatSummary().Contains("src/Sample.cs"),
                "Modified local files report LocalBuildAvailable without remote pull.");

            ProjectUpdateReport localCommit = ProjectUpdateChecker.Evaluate(fakeProject, "RainbowDash.exe", baseUtc,
                "main", "abcdef1", "new feature", baseUtc.AddSeconds(30), false, new string[0], false, "offline", 0, new string[0]);
            Check(localCommit.Status == ProjectUpdateStatus.LocalBuildAvailable && localCommit.HasNewerLocalCommit &&
                localCommit.FormatSummary().Contains("abcdef1") && localCommit.FormatSummary().Contains("offline"),
                "Newer local commit reports LocalBuildAvailable even when remote check is offline.");

            ProjectUpdateReport remoteBehind = ProjectUpdateChecker.Evaluate(fakeProject, "RainbowDash.exe", baseUtc,
                "main", "2f1fe3e", "smooth frames", baseUtc.AddMinutes(-3), true, new string[0], true, "", 2,
                new string[] { "a1b2c3d Add menu grouping", "e4f5a6b Add updater" });
            Check(remoteBehind.Status == ProjectUpdateStatus.RemoteUpdateAvailable && remoteBehind.ShouldPullRemote &&
                remoteBehind.FormatSummary().Contains("2 个新提交") && remoteBehind.FormatSummary().Contains("a1b2c3d") &&
                remoteBehind.FormatSummary().Contains("自动暂存"),
                "Remote updates behind upstream report RemoteUpdateAvailable with commit list and autostash notice.");

            string script = ProjectUpdateChecker.BuildUpdaterScript(12345, @"C:\Users\O'Brien\rainbow-dash", true, true, @"C:\Logs\update.log");
            Check(script.Contains("$waitPid = 12345") &&
                script.Contains("O''Brien") &&
                script.Contains("$pullRemote = $true") &&
                script.Contains("$autoStash = $true") &&
                script.Contains("--autostash") &&
                script.Contains("build.ps1") &&
                script.Contains("Start-Process -FilePath $exePath") &&
                script.Contains("Remove-Item -LiteralPath $MyInvocation.MyCommand.Path"),
                "BuildUpdaterScript escapes quotes, waits for PID, pulls with autostash, rebuilds, relaunches, and cleans up.");

            string localOnlyScript = ProjectUpdateChecker.BuildUpdaterScript(555, fakeProject, false, false, Path.Combine(tempRoot, "u.log"));
            Check(localOnlyScript.Contains("$pullRemote = $false") && localOnlyScript.Contains("build.ps1"),
                "Local-only updater script skips remote pull and runs build.ps1.");

            TestUpdaterPull(tempRoot, 0);
            TestUpdaterPull(tempRoot, 23);
            TestGitUpdateChecks(tempRoot);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                foreach (string file in Directory.GetFiles(tempRoot, "*", SearchOption.AllDirectories))
                {
                    FileAttributes attributes = File.GetAttributes(file);
                    if ((attributes & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
                }
                Directory.Delete(tempRoot, true);
            }
        }
    }

    private static void TestGitUpdateChecks(string tempRoot)
    {
        try
        {
            RunGit(tempRoot, "--version");
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            if (error.NativeErrorCode != 2) throw;
            Console.WriteLine("Git integration checks skipped because Git is unavailable.");
            return;
        }

        string author = "-c user.name=UpdaterTest -c user.email=updater-test@example.invalid -c commit.gpgsign=false ";
        string seed = Path.Combine(tempRoot, "seed");
        Directory.CreateDirectory(Path.Combine(seed, "src"));
        File.WriteAllText(Path.Combine(seed, "src", "Sample.cs"), "class Sample {}");
        File.WriteAllText(Path.Combine(seed, "build.ps1"), "Write-Output 'ok'");
        RunGit(seed, "init");
        RunGit(seed, "symbolic-ref HEAD refs/heads/main");
        RunGit(seed, "add .");
        RunGit(seed, author + "commit -m Initial");
        RunGit(tempRoot, "clone --bare seed origin.git");
        RunGit(tempRoot, "clone origin.git checkout");
        RunGit(seed, "remote add origin ../origin.git");
        string checkout = Path.Combine(tempRoot, "checkout");
        string linked = Path.Combine(tempRoot, "linked");
        RunGit(checkout, "worktree add -b linked \"" + linked + "\"");
        RunGit(linked, "branch --set-upstream-to=origin/main");

        RunGit(seed, author + "commit --allow-empty -m \"Update with a multiword subject\"");
        RunGit(seed, "push origin HEAD:main");
        string linkedExe = CreateCurrentExecutable(linked);
        string checkoutExe = CreateCurrentExecutable(checkout);
        ProjectUpdateReport linkedReport = ProjectUpdateChecker.Check(linked, linkedExe);
        Check(linkedReport.RemoteChecked && linkedReport.ShouldPullRemote && linkedReport.RemoteBehindCount == 1,
            "A linked worktree checks its upstream like a regular Git checkout: " + linkedReport.FormatSummary());

        ProjectUpdateReport behind = ProjectUpdateChecker.Check(checkout, checkoutExe);
        Check(behind.ShouldPullRemote && behind.RemoteSubjects.Length == 1 &&
            behind.FormatSummary().Contains("Update with a multiword subject"),
            "A fast-forward update includes its complete subject: " + behind.FormatSummary());

        RunGit(checkout, author + "commit --allow-empty -m Local");
        ProjectUpdateReport diverged = ProjectUpdateChecker.Check(checkout, checkoutExe);
        Check(diverged.Status == ProjectUpdateStatus.RemoteDiverged && diverged.RemoteChecked &&
            diverged.LocalAheadCount == 1 && diverged.RemoteBehindCount == 1 && !diverged.ShouldPullRemote &&
            !diverged.HasLocalBuild && diverged.FormatSummary().Contains("分叉"),
            "A diverged branch explains why its remote update cannot be pulled: " + diverged.FormatSummary());

        File.SetLastWriteTimeUtc(Path.Combine(checkout, "src", "Sample.cs"), File.GetLastWriteTimeUtc(checkoutExe).AddSeconds(10));
        ProjectUpdateReport divergedWithLocalChanges = ProjectUpdateChecker.Check(checkout, checkoutExe);
        Check(divergedWithLocalChanges.HasLocalBuild && !divergedWithLocalChanges.ShouldPullRemote &&
            divergedWithLocalChanges.FormatSummary().Contains("src/Sample.cs"),
            "A diverged branch can still offer to rebuild its own newer files: " + divergedWithLocalChanges.FormatSummary());
    }

    private static string CreateCurrentExecutable(string directory)
    {
        string executable = Path.Combine(directory, "RainbowDash.exe");
        File.WriteAllBytes(executable, new byte[] { 1, 2, 3 });
        File.SetLastWriteTimeUtc(executable, DateTime.UtcNow.AddMinutes(1));
        return executable;
    }

    private static void RunGit(string directory, string arguments)
    {
        ProcessStartInfo start = new ProcessStartInfo("git", arguments)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using (Process process = Process.Start(start))
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(10000))
            {
                process.Kill();
                process.WaitForExit();
                throw new Exception("Git command timed out: " + arguments);
            }
            if (process.ExitCode != 0)
                throw new Exception("Git command failed: " + arguments + "\n" + stdout.Result + stderr.Result);
        }
    }

    private static void TestUpdaterPull(string tempRoot, int gitExitCode)
    {
        string project = Path.Combine(tempRoot, "pull-" + gitExitCode);
        Directory.CreateDirectory(project);
        string logPath = Path.Combine(project, "update.log");
        File.WriteAllText(Path.Combine(project, "build.ps1"),
            "Set-Content -LiteralPath (Join-Path $PSScriptRoot 'build-reached') -Value 'yes'");
        File.WriteAllText(Path.Combine(project, "update.ps1"),
            ProjectUpdateChecker.BuildUpdaterScript(0, project, true, true, logPath), Encoding.UTF8);
        string harness = Path.Combine(project, "test-update.ps1");
        File.WriteAllText(harness,
            "function git { & cmd.exe /d /c 'echo git-progress 1>&2 & exit /b " + gitExitCode + "' }\r\n" +
            "function Start-Process { }\r\n" +
            "function Add-Type { throw 'The test must not display a dialog.' }\r\n" +
            "& (Join-Path $PSScriptRoot 'update.ps1')\r\n");

        string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        ProcessStartInfo start = new ProcessStartInfo(powershell,
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + harness + "\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using (Process process = Process.Start(start))
        {
            if (!process.WaitForExit(10000))
            {
                process.Kill();
                process.WaitForExit();
                throw new Exception("Update script timed out in the test project.");
            }
            Check(process.ExitCode == 0, "Update harness completed.");
        }

        string log = File.ReadAllText(logPath);
        bool built = File.Exists(Path.Combine(project, "build-reached"));
        if (gitExitCode == 0)
            Check(built && log.Contains("git-progress") && !log.Contains("ERROR:"),
                "Successful Git stderr is logged and does not prevent the build. " + log);
        else
            Check(!built && log.Contains("ERROR: git pull failed:") && log.Contains("git-progress"),
                "A nonzero Git exit code still stops the update before the build. " + log);
    }

    private static void TestGroupedContextMenu(string assetsDir)
    {
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        Application app = Application.Current ?? new Application();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        PetWindow window = new PetWindow(new string[] { "--demo", "--smoke-test", "--preview-state", "idle", "--assets-dir", assetsDir }, null);
        try
        {
            window.Show();
            Pump();

            Grid root = (Grid)Field(window, "root");
            ContextMenu menu = root.ContextMenu;
            MenuItem[] topItems = menu.Items.OfType<MenuItem>().ToArray();
            string[] topHeaders = topItems.Select(m => (string)m.Header).ToArray();

            string[] expectedTop = new string[] {
                "云宝 · Rainbow Dash",
                "额度",
                "和云宝互动",
                "专注冲刺（番茄钟）",
                "休息与睡眠",
                "行为与陪伴",
                "窗口与显示",
                "检查更新",
                "隐藏到托盘",
                "退出云宝"
            };
            Check(topHeaders.SequenceEqual(expectedTop),
                "Top-level context menu is consolidated into 10 crisp entries: " + String.Join(", ", topHeaders));

            List<string> allHeaders = new List<string>();
            CollectAllHeaders(menu, allHeaders);
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < allHeaders.Count; i++)
            {
                Check(seen.Add(allHeaders[i]), "Context menu contains no duplicate header: " + allHeaders[i]);
            }

            MenuItem quotaMenu = topItems.Single(m => (string)m.Header == "额度");
            string[] quotaHeaders = quotaMenu.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToArray();
            Check(quotaHeaders.SequenceEqual(new string[] { "刷新额度", "查看额度详情", "显示 / 隐藏额度圆环" }),
                "Quota submenu groups refresh, details, and show/hide ring.");

            MenuItem behaviorMenu = topItems.Single(m => (string)m.Header == "行为与陪伴");
            MenuItem[] behaviorItems = behaviorMenu.Items.OfType<MenuItem>().ToArray();
            MenuItem idleStanceMenu = behaviorItems.Single(m => (string)m.Header == "待机姿态");
            MenuItem walkRangeMenu = behaviorItems.Single(m => (string)m.Header == "行走范围");
            MenuItem flightRangeMenu = behaviorItems.Single(m => (string)m.Header == "飞行范围");
            Check(behaviorItems.Any(m => (string)m.Header == "待机时自由走动与飞行") &&
                idleStanceMenu.Items.OfType<MenuItem>().Count() == 4 &&
                walkRangeMenu.Items.OfType<MenuItem>().Count() == 4 &&
                flightRangeMenu.Items.OfType<MenuItem>().Count() == 4,
                "Behavior submenu exposes IdleStance 4-mode selector, autonomous roaming toggle, plus 4-tier Walk and Flight range selectors.");

            MenuItem interactMenu = topItems.Single(m => (string)m.Header == "和云宝互动");
            MenuItem actionsMenu = interactMenu.Items.OfType<MenuItem>().Single(m => (string)m.Header == "云宝的小动作");
            string[] actionHeaders = actionsMenu.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToArray();
            Check(actionHeaders.Contains("戴墨镜抹防晒霜") && actionHeaders.Contains("坐着看报纸") && !actionHeaders.Contains("坐着歇会儿"),
                "Actions submenu includes both 24-frame sitting idle postures (sunscreen & newspaper).");

            MenuItem windowMenu = topItems.Single(m => (string)m.Header == "窗口与显示");
            string[] windowHeaders = windowMenu.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToArray();
            Check(windowHeaders.Contains("专注模式") &&
                windowHeaders.Contains("收边") &&
                !windowHeaders.Contains("展开云宝") &&
                windowHeaders.Contains("切换显示状态") &&
                windowHeaders.Contains("减少动效") &&
                windowHeaders.Contains("桌宠大小") &&
                windowHeaders.Contains("保持置顶") &&
                windowHeaders.Contains("透明空白可以点穿") &&
                windowHeaders.Contains("拖到边缘时躲藏") &&
                windowHeaders.Contains("全屏时自动收边") &&
                windowHeaders.Contains("开机自动启动"),
                "Window & Display submenu groups all window, docking, scale, auto-start, and accessibility controls.");

            var monitors = (IList<EdgeMonitor>)Call(window, "GetEdgeMonitors");
            if (monitors != null && monitors.Count > 0)
            {
                EdgeDockTarget target = EdgeDockGeometry.Resolve(DockEdge.Right, "", 0.5, monitors, false);
                if (target != null)
                {
                    Call(window, "EnterDock", target, false);
                    menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent, menu));
                    string[] dockedHeaders = windowMenu.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToArray();
                    Check(dockedHeaders.Contains("展开云宝") && !dockedHeaders.Contains("收边"),
                        "Dynamic dock toggle switches label from 收边 to 展开云宝 while docked.");
                    Call(window, "ExpandDock", false);
                    menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent, menu));
                    string[] expandedHeaders = windowMenu.Items.OfType<MenuItem>().Select(m => (string)m.Header).ToArray();
                    Check(expandedHeaders.Contains("收边") && !expandedHeaders.Contains("展开云宝"),
                        "Dynamic dock toggle restores label to 收边 after expanding.");
                }
            }

            Call(window, "CheckForProjectUpdates");
            Check(!(bool)Field(window, "updateCheckInProgress"),
                "CheckForProjectUpdates stays safely inert in --demo/--smoke-test mode.");
        }
        finally
        {
            window.Close();
        }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.WriteLine("Pass the runtime assets directory.");
            return 2;
        }
        try
        {
            string assetsDir = Path.GetFullPath(args[0]);
            string repoRoot = Path.GetDirectoryName(assetsDir);
            TestUpdaterLogic(repoRoot);
            TestGroupedContextMenu(assetsDir);
            Console.WriteLine("PASS " + checks + " menu and updater checks");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine("FAIL " + error);
            return 1;
        }
    }
}
