using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;

namespace RainbowDashDesktop
{
    internal enum ProjectUpdateStatus
    {
        NotAProjectDirectory,
        UpToDate,
        LocalBuildAvailable,
        RemoteUpdateAvailable,
        RemoteDiverged
    }

    internal sealed class ProjectUpdateReport
    {
        public ProjectUpdateStatus Status;
        public string ProjectDirectory;
        public string RunningExecutablePath;
        public DateTime RunningExecutableWriteUtc;
        public string Branch;
        public string HeadShortHash;
        public string HeadSubject;
        public DateTime? HeadCommitUtc;
        public bool HasNewerLocalCommit;
        public bool HasDirtyWorktree;
        public string[] ModifiedLocalFiles = new string[0];
        public bool RemoteChecked;
        public string RemoteError;
        public int LocalAheadCount;
        public int RemoteBehindCount;
        public string[] RemoteSubjects = new string[0];

        public bool HasLocalBuild { get { return HasNewerLocalCommit || ModifiedLocalFiles.Length > 0; } }
        public bool ShouldPullRemote { get { return Status == ProjectUpdateStatus.RemoteUpdateAvailable && RemoteBehindCount > 0; } }

        public string FormatSummary()
        {
            if (Status == ProjectUpdateStatus.NotAProjectDirectory)
                return "当前运行目录未找到项目源码或 build.ps1，无法自动检查与编译更新。";

            StringBuilder sb = new StringBuilder();
            if (Status == ProjectUpdateStatus.RemoteDiverged)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "本地分支与远程分支已分叉（本地独有 {0} 个提交，远程独有 {1} 个提交）。请先在 Git 中处理分叉，再检查远程更新。",
                    LocalAheadCount, RemoteBehindCount);
                sb.AppendLine();
            }

            if (Status == ProjectUpdateStatus.RemoteUpdateAvailable)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, "发现远程仓库有 {0} 个新提交可更新：", RemoteBehindCount);
                sb.AppendLine();
                for (int i = 0; i < RemoteSubjects.Length && i < 5; i++)
                {
                    sb.Append("  • ");
                    sb.AppendLine(RemoteSubjects[i]);
                }
                if (HasDirtyWorktree)
                    sb.AppendLine("提示：本地有未提交修改，更新时将自动暂存并还原。");
            }
            else if (HasLocalBuild)
            {
                sb.AppendLine("检测到本地项目有新改动，尚未编译应用到当前运行的云宝：");
                if (HasNewerLocalCommit && !String.IsNullOrEmpty(HeadShortHash))
                    sb.AppendFormat(CultureInfo.InvariantCulture, "  • 最新提交：{0} {1}\n", HeadShortHash, HeadSubject ?? "");
                if (ModifiedLocalFiles != null && ModifiedLocalFiles.Length > 0)
                {
                    int shown = Math.Min(5, ModifiedLocalFiles.Length);
                    for (int i = 0; i < shown; i++)
                        sb.AppendFormat(CultureInfo.InvariantCulture, "  • 已更新文件：{0}\n", ModifiedLocalFiles[i]);
                    if (ModifiedLocalFiles.Length > shown)
                        sb.AppendFormat(CultureInfo.InvariantCulture, "  • 以及另外 {0} 个文件\n", ModifiedLocalFiles.Length - shown);
                }
            }
            else if (Status == ProjectUpdateStatus.UpToDate)
            {
                sb.AppendLine(RemoteChecked ? "当前运行的云宝已是最新版本。" : "本地源码与当前运行程序一致（未检查远程更新）。");
            }

            if (!String.IsNullOrEmpty(Branch) || !String.IsNullOrEmpty(HeadShortHash))
            {
                sb.AppendLine();
                sb.AppendFormat(CultureInfo.InvariantCulture, "当前版本：{0} · {1}",
                    String.IsNullOrEmpty(Branch) ? "本地源码" : Branch,
                    String.IsNullOrEmpty(HeadShortHash) ? "未提交" : HeadShortHash);
                if (!String.IsNullOrEmpty(HeadSubject))
                {
                    sb.Append("（");
                    sb.Append(HeadSubject);
                    sb.Append("）");
                }
                sb.AppendLine();
            }

            if (RunningExecutableWriteUtc > DateTime.MinValue)
                sb.AppendFormat(CultureInfo.InvariantCulture, "当前程序编译时间：{0}\n",
                    RunningExecutableWriteUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));

            if (!RemoteChecked && !String.IsNullOrEmpty(RemoteError))
                sb.AppendFormat(CultureInfo.InvariantCulture, "远程检查说明：{0}\n", RemoteError);

            return sb.ToString().TrimEnd();
        }
    }

    internal static class ProjectUpdateChecker
    {
        private static readonly DateTime UnixEpochUtc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static string FindProjectRoot(string startDirectory)
        {
            if (String.IsNullOrWhiteSpace(startDirectory)) return null;
            string current = Path.GetFullPath(startDirectory);
            for (int depth = 0; depth < 4 && !String.IsNullOrEmpty(current); depth++)
            {
                if (File.Exists(Path.Combine(current, "build.ps1")) && Directory.Exists(Path.Combine(current, "src")))
                    return current;
                DirectoryInfo parent = Directory.GetParent(current);
                current = parent != null ? parent.FullName : null;
            }
            return null;
        }

        public static string[] CollectNewerProjectFiles(string projectDir, DateTime runningExeWriteUtc)
        {
            List<string> newer = new List<string>();
            if (String.IsNullOrWhiteSpace(projectDir) || !Directory.Exists(projectDir)) return newer.ToArray();
            DateTime threshold = runningExeWriteUtc.AddSeconds(2);

            foreach (string name in new string[] { "build.ps1", "RainbowDash.manifest" })
            {
                string file = Path.Combine(projectDir, name);
                if (File.Exists(file) && File.GetLastWriteTimeUtc(file) > threshold)
                    newer.Add(name);
            }

            string srcDir = Path.Combine(projectDir, "src");
            if (Directory.Exists(srcDir))
            {
                string[] sources = Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories);
                Array.Sort(sources, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < sources.Length; i++)
                {
                    if (File.GetLastWriteTimeUtc(sources[i]) > threshold)
                        newer.Add(MakeRelativePath(projectDir, sources[i]));
                }
            }

            string assetsDir = Path.Combine(projectDir, "assets");
            if (Directory.Exists(assetsDir))
            {
                string[] manifests = new string[] { "presentation.json", "manifest.json" };
                for (int i = 0; i < manifests.Length; i++)
                {
                    string file = Path.Combine(assetsDir, manifests[i]);
                    if (File.Exists(file) && File.GetLastWriteTimeUtc(file) > threshold)
                        newer.Add(MakeRelativePath(projectDir, file));
                }
            }
            return newer.ToArray();
        }

        public static ProjectUpdateReport Evaluate(
            string projectDir,
            string runningExePath,
            DateTime runningExeWriteUtc,
            string branch,
            string headShortHash,
            string headSubject,
            DateTime? headCommitUtc,
            bool hasDirtyWorktree,
            string[] modifiedLocalFiles,
            bool remoteChecked,
            string remoteError,
            int remoteBehindCount,
            string[] remoteSubjects,
            int localAheadCount = 0)
        {
            ProjectUpdateReport report = new ProjectUpdateReport
            {
                ProjectDirectory = projectDir,
                RunningExecutablePath = runningExePath,
                RunningExecutableWriteUtc = runningExeWriteUtc,
                Branch = branch ?? "",
                HeadShortHash = headShortHash ?? "",
                HeadSubject = headSubject ?? "",
                HeadCommitUtc = headCommitUtc,
                HasDirtyWorktree = hasDirtyWorktree,
                ModifiedLocalFiles = modifiedLocalFiles ?? new string[0],
                RemoteChecked = remoteChecked,
                RemoteError = remoteError ?? "",
                LocalAheadCount = Math.Max(0, localAheadCount),
                RemoteBehindCount = Math.Max(0, remoteBehindCount),
                RemoteSubjects = remoteSubjects ?? new string[0]
            };

            if (String.IsNullOrWhiteSpace(projectDir))
            {
                report.Status = ProjectUpdateStatus.NotAProjectDirectory;
                return report;
            }

            report.HasNewerLocalCommit = headCommitUtc.HasValue && headCommitUtc.Value > runningExeWriteUtc.AddSeconds(2);
            if (report.RemoteBehindCount > 0 && report.LocalAheadCount > 0)
                report.Status = ProjectUpdateStatus.RemoteDiverged;
            else if (report.RemoteBehindCount > 0)
                report.Status = ProjectUpdateStatus.RemoteUpdateAvailable;
            else if (report.HasLocalBuild)
                report.Status = ProjectUpdateStatus.LocalBuildAvailable;
            else
                report.Status = ProjectUpdateStatus.UpToDate;
            return report;
        }

        public static ProjectUpdateReport Check(string startDirectory, string runningExePath)
        {
            string projectDir = FindProjectRoot(startDirectory);
            DateTime exeWriteUtc = !String.IsNullOrWhiteSpace(runningExePath) && File.Exists(runningExePath)
                ? File.GetLastWriteTimeUtc(runningExePath)
                : DateTime.MinValue;
            if (String.IsNullOrEmpty(projectDir))
                return Evaluate(null, runningExePath, exeWriteUtc, null, null, null, null, false, null, false, null, 0, null);

            string[] modifiedLocalFiles = CollectNewerProjectFiles(projectDir, exeWriteUtc);
            string branch = "";
            string headHash = "";
            string headSubject = "";
            DateTime? headCommitUtc = null;
            bool dirty = false;
            bool remoteChecked = false;
            string remoteError = "";
            int localAhead = 0;
            int remoteBehind = 0;
            string[] remoteSubjects = new string[0];

            string gitEntry = Path.Combine(projectDir, ".git");
            if (!Directory.Exists(gitEntry) && !File.Exists(gitEntry))
            {
                remoteError = "当前目录不是 Git 仓库（例如通过 ZIP 下载），无法检查 GitHub 远程更新，仅完成本地源码检测";
            }
            else
            {
                string outText, errText;
                if (RunProcess("git", "--version", projectDir, 4000, out outText, out errText) != 0)
                {
                    remoteError = "未检测到 Git，无法检查远程仓库更新，仅完成本地源码检测";
                }
                else
                {
                    if (RunProcess("git", "rev-parse --abbrev-ref HEAD", projectDir, 4000, out outText, out errText) == 0)
                        branch = outText.Trim();

                    if (RunProcess("git", "log -1 --format=%h%x1f%ct%x1f%s", projectDir, 4000, out outText, out errText) == 0)
                    {
                        string[] parts = outText.Trim().Split('\x1f');
                        if (parts.Length >= 3)
                        {
                            headHash = parts[0].Trim();
                            long unixSeconds;
                            if (Int64.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out unixSeconds))
                                headCommitUtc = UnixEpochUtc.AddSeconds(unixSeconds);
                            headSubject = parts[2].Trim();
                        }
                    }

                    if (RunProcess("git", "status --porcelain", projectDir, 4000, out outText, out errText) == 0)
                        dirty = !String.IsNullOrWhiteSpace(outText);

                    string upstreamOut, upstreamErr;
                    int upstreamExit = RunProcess("git", "rev-parse --abbrev-ref --symbolic-full-name @{u}", projectDir, 4000, out upstreamOut, out upstreamErr);
                    if (upstreamExit == 0 && !String.IsNullOrWhiteSpace(upstreamOut))
                    {
                        string fetchOut, fetchErr;
                        int fetchExit = RunProcess("git", "fetch --quiet", projectDir, 10000, out fetchOut, out fetchErr);
                        if (fetchExit == 0)
                        {
                            string comparisonOut, comparisonErr;
                            if (RunProcess("git", "rev-list --left-right --count HEAD...@{u}", projectDir, 4000, out comparisonOut, out comparisonErr) == 0)
                            {
                                string[] counts = comparisonOut.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                                int ahead, behind;
                                if (counts.Length == 2 &&
                                    Int32.TryParse(counts[0], NumberStyles.None, CultureInfo.InvariantCulture, out ahead) &&
                                    Int32.TryParse(counts[1], NumberStyles.None, CultureInfo.InvariantCulture, out behind))
                                {
                                    localAhead = ahead;
                                    remoteBehind = behind;
                                    remoteChecked = true;
                                }
                            }
                            if (!remoteChecked)
                                remoteError = "无法比较本地与远程提交，已完成本地项目检测";
                            if (remoteBehind > 0 && localAhead == 0)
                            {
                                string logOut, logErr;
                                if (RunProcess("git", "log -n 5 \"--format=%h %s\" HEAD..@{u}", projectDir, 4000, out logOut, out logErr) == 0)
                                {
                                    string[] lines = logOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                                    remoteSubjects = lines;
                                }
                            }
                        }
                        else
                        {
                            remoteError = "暂无法连接远程仓库，已完成本地项目检测";
                        }
                    }
                    else
                    {
                        remoteError = "当前分支未配置远程追踪，已完成本地项目检测";
                    }
                }
            }

            return Evaluate(projectDir, runningExePath, exeWriteUtc, branch, headHash, headSubject, headCommitUtc,
                dirty, modifiedLocalFiles, remoteChecked, remoteError, remoteBehind, remoteSubjects, localAhead);
        }

        public static string BuildUpdaterScript(int waitProcessId, string projectDir, bool pullRemote, bool autoStash, string logPath)
        {
            string safeProject = EscapeSingleQuoted(projectDir ?? "");
            string safeLog = EscapeSingleQuoted(logPath ?? "");
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendFormat(CultureInfo.InvariantCulture, "$waitPid = {0}\r\n", Math.Max(0, waitProcessId));
            sb.AppendFormat(CultureInfo.InvariantCulture, "$projectDir = '{0}'\r\n", safeProject);
            sb.AppendFormat(CultureInfo.InvariantCulture, "$logPath = '{0}'\r\n", safeLog);
            sb.AppendFormat(CultureInfo.InvariantCulture, "$pullRemote = ${0}\r\n", pullRemote ? "true" : "false");
            sb.AppendFormat(CultureInfo.InvariantCulture, "$autoStash = ${0}\r\n", autoStash ? "true" : "false");
            sb.AppendLine("$exePath = Join-Path $projectDir 'RainbowDash.exe'");
            sb.AppendLine("function Write-UpdateLog([string]$msg) {");
            sb.AppendLine("    try {");
            sb.AppendLine("        $dir = Split-Path -Parent $logPath");
            sb.AppendLine("        if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }");
            sb.AppendLine("        Add-Content -LiteralPath $logPath -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' ' + $msg) -Encoding utf8");
            sb.AppendLine("    } catch { }");
            sb.AppendLine("}");
            sb.AppendLine("function Show-UpdateError([string]$msg) {");
            sb.AppendLine("    try {");
            sb.AppendLine("        Add-Type -AssemblyName PresentationFramework");
            sb.AppendLine("        [System.Windows.MessageBox]::Show($msg, '云宝 · 更新失败', [System.Windows.MessageBoxButton]::OK, [System.Windows.MessageBoxImage]::Error) | Out-Null");
            sb.AppendLine("    } catch { }");
            sb.AppendLine("}");
            sb.AppendLine("try {");
            sb.AppendLine("    if ($waitPid -gt 0) {");
            sb.AppendLine("        for ($i = 0; $i -lt 60; $i++) {");
            sb.AppendLine("            if (-not (Get-Process -Id $waitPid -ErrorAction SilentlyContinue)) { break }");
            sb.AppendLine("            Start-Sleep -Milliseconds 250");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("    Start-Sleep -Milliseconds 300");
            sb.AppendLine("    Set-Location -LiteralPath $projectDir");
            sb.AppendLine("    if ($pullRemote) {");
            sb.AppendLine("        Write-UpdateLog 'Pulling remote updates...'");
            sb.AppendLine("        $pullArgs = if ($autoStash) { @('pull', '--ff-only', '--autostash') } else { @('pull', '--ff-only') }");
            sb.AppendLine("        $previousErrorAction = $ErrorActionPreference");
            sb.AppendLine("        try {");
            sb.AppendLine("            $ErrorActionPreference = 'Continue'");
            sb.AppendLine("            $pullOutput = & git @pullArgs 2>&1");
            sb.AppendLine("            $pullExitCode = $LASTEXITCODE");
            sb.AppendLine("        } finally {");
            sb.AppendLine("            $ErrorActionPreference = $previousErrorAction");
            sb.AppendLine("        }");
            sb.AppendLine("        Write-UpdateLog ($pullOutput -join ' | ')");
            sb.AppendLine("        if ($pullExitCode -ne 0) { throw ('git pull failed: ' + ($pullOutput -join ' ')) }");
            sb.AppendLine("    }");
            sb.AppendLine("    Write-UpdateLog 'Rebuilding RainbowDash.exe...'");
            sb.AppendLine("    $buildOutput = & (Join-Path $projectDir 'build.ps1') 2>&1");
            sb.AppendLine("    Write-UpdateLog ($buildOutput -join ' | ')");
            sb.AppendLine("    if ($LASTEXITCODE -ne 0) { throw ('build.ps1 failed: ' + ($buildOutput -join ' ')) }");
            sb.AppendLine("    Write-UpdateLog 'Relaunching updated RainbowDash.exe.'");
            sb.AppendLine("    Start-Process -FilePath $exePath -WorkingDirectory $projectDir");
            sb.AppendLine("} catch {");
            sb.AppendLine("    $err = $_.Exception.Message");
            sb.AppendLine("    Write-UpdateLog ('ERROR: ' + $err)");
            sb.AppendLine("    if (Test-Path -LiteralPath $exePath) { Start-Process -FilePath $exePath -WorkingDirectory $projectDir }");
            sb.AppendLine("    Show-UpdateError ('自动更新未能完成，已重新启动原版本。' + [Environment]::NewLine + [Environment]::NewLine + $err + [Environment]::NewLine + '日志：' + $logPath)");
            sb.AppendLine("} finally {");
            sb.AppendLine("    try { Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue } catch { }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string EscapeSingleQuoted(string value)
        {
            return (value ?? "").Replace("'", "''");
        }

        private static string MakeRelativePath(string rootDir, string filePath)
        {
            string normalizedRoot = rootDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (filePath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
                return filePath.Substring(normalizedRoot.Length).Replace('\\', '/');
            return Path.GetFileName(filePath);
        }

        private static int RunProcess(string fileName, string arguments, string workingDir, int timeoutMs, out string stdout, out string stderr)
        {
            stdout = "";
            stderr = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    WorkingDirectory = workingDir,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                using (Process proc = Process.Start(psi))
                {
                    if (proc == null) return -1;
                    StringBuilder outBuf = new StringBuilder();
                    StringBuilder errBuf = new StringBuilder();
                    proc.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) outBuf.AppendLine(e.Data); };
                    proc.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null) errBuf.AppendLine(e.Data); };
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch { }
                        return -2;
                    }
                    proc.WaitForExit();
                    stdout = outBuf.ToString();
                    stderr = errBuf.ToString();
                    return proc.ExitCode;
                }
            }
            catch (Exception ex)
            {
                stderr = ex.Message;
                return -1;
            }
        }
    }

    internal sealed partial class PetWindow
    {
        private bool updateCheckInProgress;

        private void CheckForProjectUpdates()
        {
            if (demo || smokeTest || closing || updateCheckInProgress) return;
            updateCheckInProgress = true;
            long now = interactionClock.ElapsedMilliseconds;
            TriggerCustomRainbowCue(RainbowCue.MidTaskCheckIn, "我去帮你瞄一眼项目有没有新更新！", now);

            string exePath = Assembly.GetExecutingAssembly().Location;
            string startDir = Path.GetDirectoryName(exePath);
            ThreadPool.QueueUserWorkItem(delegate
            {
                ProjectUpdateReport report;
                try
                {
                    report = ProjectUpdateChecker.Check(startDir, exePath);
                }
                catch (Exception ex)
                {
                    App.Log("Check updates", ex);
                    report = new ProjectUpdateReport { Status = ProjectUpdateStatus.NotAProjectDirectory };
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    updateCheckInProgress = false;
                    if (closing) return;
                    PresentUpdateReport(report);
                }));
            });
        }

        private MessageBoxResult ShowUpdateMessageBox(string text, string caption, MessageBoxButton buttons, MessageBoxImage icon, MessageBoxResult defaultResult)
        {
            if (IsVisible)
                return MessageBox.Show(this, text, caption, buttons, icon, defaultResult);
            return MessageBox.Show(text, caption, buttons, icon, defaultResult);
        }

        private void PresentUpdateReport(ProjectUpdateReport report)
        {
            if (report == null || report.Status == ProjectUpdateStatus.NotAProjectDirectory ||
                (report.Status == ProjectUpdateStatus.RemoteDiverged && !report.HasLocalBuild))
            {
                ShowUpdateMessageBox(
                    report != null ? report.FormatSummary() : "未找到项目源码目录，无法检查更新。",
                    "云宝 · 检查更新",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information,
                    MessageBoxResult.OK);
                return;
            }

            bool hasUpdate = report.ShouldPullRemote || report.HasLocalBuild;
            string question = report.ShouldPullRemote
                ? "\n\n是否立即自动更新、重新编译并重启云宝？"
                : "\n\n是否重新编译本地源码并重启云宝？";
            MessageBoxResult defaultChoice = hasUpdate ? MessageBoxResult.Yes : MessageBoxResult.No;
            MessageBoxResult choice = ShowUpdateMessageBox(
                report.FormatSummary() + question,
                hasUpdate ? "云宝 · 发现项目更新" : "云宝 · 检查更新",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information,
                defaultChoice);
            if (choice != MessageBoxResult.Yes) return;

            StartSelfUpdate(report);
        }

        private void StartSelfUpdate(ProjectUpdateReport report)
        {
            if (report == null || String.IsNullOrEmpty(report.ProjectDirectory)) return;
            try
            {
                string scriptPath = Path.Combine(Path.GetTempPath(), "RainbowDashUpdater-" + Guid.NewGuid().ToString("N") + ".ps1");
                string logPath = Path.Combine(App.UserDirectory, "update.log");
                int pid = Process.GetCurrentProcess().Id;
                string script = ProjectUpdateChecker.BuildUpdaterScript(pid, report.ProjectDirectory, report.ShouldPullRemote, report.HasDirtyWorktree, logPath);
                File.WriteAllText(scriptPath, script, new UTF8Encoding(true));

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\"",
                    WorkingDirectory = report.ProjectDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                Process.Start(psi);
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                App.Log("Start self update", ex);
                ShowUpdateMessageBox(
                    "无法启动自动更新脚本：" + ex.Message,
                    "云宝 · 更新失败",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error,
                    MessageBoxResult.OK);
            }
        }
    }
}
