using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml;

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

    internal sealed class RemoteCommitEntry
    {
        public string Sha;
        public string ShortSha;
        public string Subject;
        public DateTime UpdatedUtc;
    }

    internal sealed class RemoteReleaseInfo
    {
        public string TagName = "";
        public string Name = "";
        public string Body = "";
        public string TargetCommitish = "";
        public DateTime CreatedAtUtc = DateTime.MinValue;
        public bool Prerelease;
        public string AttachmentZipUrl = "";
        public string AttachmentName = "";

        public bool HasDirectZipAttachment
        {
            get { return !String.IsNullOrEmpty(AttachmentZipUrl); }
        }
    }

    internal sealed class InstalledBuildInfo
    {
        public string Commit = "";
        public string ShortCommit = "";
        public string Branch = "";
        public string ReleaseTag = "";
        public string Subject = "";
        public DateTime? BuiltUtc;
    }

    internal sealed class ProjectUpdateReport
    {
        public ProjectUpdateStatus Status;
        public string ProjectDirectory;
        public string InstallDirectory;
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
        public bool UsesArchiveUpdate;
        public string RemoteSource = "";
        public string RepoOwner = "";
        public string RepoName = "";
        public string InstalledCommit = "";
        public string InstalledReleaseTag = "";
        public string RemoteReleaseTag = "";
        public string RemoteLatestCommit = "";
        public string RemoteLatestSubject = "";
        public DateTime? RemoteLatestCommitUtc;
        public string RemoteArchiveUrl = "";
        public bool IsGiteeReleaseAttachment;
        public string RemoteWebUrl = "";

        public bool HasLocalBuild { get { return HasNewerLocalCommit || ModifiedLocalFiles.Length > 0; } }
        public bool ShouldPullRemote { get { return Status == ProjectUpdateStatus.RemoteUpdateAvailable && RemoteBehindCount > 0 && !UsesArchiveUpdate; } }
        public bool ShouldDownloadArchive { get { return Status == ProjectUpdateStatus.RemoteUpdateAvailable && RemoteBehindCount > 0 && UsesArchiveUpdate && !String.IsNullOrEmpty(RemoteArchiveUrl); } }
        public bool CanAutoUpdate { get { return ShouldPullRemote || ShouldDownloadArchive || HasLocalBuild; } }

        public string UpdateKey
        {
            get
            {
                if (!String.IsNullOrEmpty(RemoteReleaseTag))
                    return "release:" + RemoteReleaseTag;
                if (!String.IsNullOrEmpty(RemoteLatestCommit))
                    return "remote:" + RemoteLatestCommit;
                if (Status == ProjectUpdateStatus.RemoteUpdateAvailable && RemoteSubjects != null && RemoteSubjects.Length > 0)
                    return "remote:" + RemoteBehindCount.ToString(CultureInfo.InvariantCulture) + ":" + RemoteSubjects[0];
                if (HasLocalBuild)
                    return "local:" + (HeadShortHash ?? "") + ":" + (ModifiedLocalFiles != null ? ModifiedLocalFiles.Length : 0).ToString(CultureInfo.InvariantCulture);
                return "";
            }
        }

        public string FormatSummary()
        {
            if (Status == ProjectUpdateStatus.NotAProjectDirectory && !RemoteChecked)
            {
                if (!String.IsNullOrEmpty(RemoteError))
                    return "暂无法连接更新服务器（Gitee / GitHub）：" + RemoteError;
                return "当前运行目录未找到项目源码或 build.ps1，无法自动检查与编译更新。";
            }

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
                if (IsGiteeReleaseAttachment && !String.IsNullOrEmpty(RemoteReleaseTag))
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "发现 Gitee 新发行版 {0}（共 {1} 个新提交可更新）：", RemoteReleaseTag, RemoteBehindCount);
                    sb.AppendLine();
                }
                else
                {
                    string srcTag = !String.IsNullOrEmpty(RemoteSource) ? "（" + RemoteSource + "）" : "";
                    sb.AppendFormat(CultureInfo.InvariantCulture, "发现远程仓库{0}有 {1} 个新提交可更新：", srcTag, RemoteBehindCount);
                    sb.AppendLine();
                }

                for (int i = 0; i < RemoteSubjects.Length && i < 5; i++)
                {
                    sb.Append("  • ");
                    sb.AppendLine(RemoteSubjects[i]);
                }

                if (IsGiteeReleaseAttachment)
                    sb.AppendLine("提示：无需安装 Git，确认后将直接从 Gitee 国内高速线路下载更新包并自动重启云宝。");
                else if (UsesArchiveUpdate)
                    sb.AppendLine("提示：无需安装 Git，确认后将自动下载最新版、原地更新并重启云宝。");
                else if (HasDirtyWorktree)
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
                if (RemoteChecked)
                {
                    string via = !String.IsNullOrEmpty(RemoteSource) ? "（已通过 " + RemoteSource + " 校验）" : "";
                    sb.AppendLine("当前运行的云宝已是最新版本" + via + "。");
                }
                else
                {
                    sb.AppendLine("本地源码与当前运行程序一致（未检查远程更新）。");
                }
            }

            if (!String.IsNullOrEmpty(Branch) || !String.IsNullOrEmpty(HeadShortHash) || !String.IsNullOrEmpty(InstalledReleaseTag))
            {
                sb.AppendLine();
                sb.AppendFormat(CultureInfo.InvariantCulture, "当前版本：{0} · {1}",
                    String.IsNullOrEmpty(Branch) ? "本地版本" : Branch,
                    !String.IsNullOrEmpty(InstalledReleaseTag) ? InstalledReleaseTag
                        : (String.IsNullOrEmpty(HeadShortHash) ? "未记录提交" : HeadShortHash));
                if (!String.IsNullOrEmpty(InstalledReleaseTag) && !String.IsNullOrEmpty(HeadShortHash) &&
                    InstalledReleaseTag.IndexOf(HeadShortHash, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    sb.Append(" / ");
                    sb.Append(HeadShortHash);
                }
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
        public const string DefaultRepoOwner = "Atlantisking23";
        public const string DefaultRepoName = "rainbow-dash-desktop";
        public const string DefaultBranch = "main";
        public const string UpdateStateFileName = ".rainbow-update.json";
        private const int MaxGiteeIncrementalFiles = 40;
        private static readonly DateTime UnixEpochUtc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private static readonly Regex RepoHostRegex = new Regex(@"(?:gitee\.com|github\.com)[:/](?<owner>[A-Za-z0-9_.-]+)/(?<repo>[A-Za-z0-9_.-]+?)(?:\.git)?(?:$|\s|/)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex CommitShaRegex = new Regex(@"Commit/([0-9a-fA-F]{7,40})", RegexOptions.Compiled);
        private static readonly Regex FullHexShaRegex = new Regex(@"^[0-9a-fA-F]{40}$", RegexOptions.Compiled);

        // Optional seams for deterministic offline unit tests.
        internal static Func<string, string> RemoteTextFetcherOverride { get; set; }
        internal static Func<string, string> RemoteAtomFetcherOverride { get; set; }

        public static string BuildGiteeReleasesApiUrl(string owner, string repo)
        {
            string o = String.IsNullOrWhiteSpace(owner) ? DefaultRepoOwner : owner.Trim();
            string r = String.IsNullOrWhiteSpace(repo) ? DefaultRepoName : repo.Trim();
            return "https://gitee.com/api/v5/repos/" + o + "/" + r + "/releases?per_page=5";
        }

        public static string BuildGiteeCommitsApiUrl(string owner, string repo, string branch)
        {
            string o = String.IsNullOrWhiteSpace(owner) ? DefaultRepoOwner : owner.Trim();
            string r = String.IsNullOrWhiteSpace(repo) ? DefaultRepoName : repo.Trim();
            string b = String.IsNullOrWhiteSpace(branch) ? DefaultBranch : branch.Trim();
            return "https://gitee.com/api/v5/repos/" + o + "/" + r + "/commits?sha=" + Uri.EscapeDataString(b) + "&per_page=20";
        }

        public static string BuildGiteeCompareApiUrl(string owner, string repo, string baseSha, string headSha)
        {
            string o = String.IsNullOrWhiteSpace(owner) ? DefaultRepoOwner : owner.Trim();
            string r = String.IsNullOrWhiteSpace(repo) ? DefaultRepoName : repo.Trim();
            return "https://gitee.com/api/v5/repos/" + o + "/" + r + "/compare/" + Uri.EscapeDataString(baseSha) + "..." + Uri.EscapeDataString(headSha);
        }

        public static string BuildGiteeBlobApiUrl(string owner, string repo, string blobSha)
        {
            string o = String.IsNullOrWhiteSpace(owner) ? DefaultRepoOwner : owner.Trim();
            string r = String.IsNullOrWhiteSpace(repo) ? DefaultRepoName : repo.Trim();
            return "https://gitee.com/api/v5/repos/" + o + "/" + r + "/git/blobs/" + Uri.EscapeDataString(blobSha);
        }

        public static string BuildGiteeReleasesWebUrl(string owner, string repo)
        {
            string o = String.IsNullOrWhiteSpace(owner) ? DefaultRepoOwner : owner.Trim();
            string r = String.IsNullOrWhiteSpace(repo) ? DefaultRepoName : repo.Trim();
            return "https://gitee.com/" + o + "/" + r + "/releases";
        }

        public static string BuildAtomFeedUrl(string owner, string repo, string branch)
        {
            string o = String.IsNullOrWhiteSpace(owner) ? DefaultRepoOwner : owner.Trim();
            string r = String.IsNullOrWhiteSpace(repo) ? DefaultRepoName : repo.Trim();
            string b = String.IsNullOrWhiteSpace(branch) ? DefaultBranch : branch.Trim();
            return "https://github.com/" + o + "/" + r + "/commits/" + b + ".atom";
        }

        public static string BuildArchiveZipUrl(string owner, string repo, string branch)
        {
            string o = String.IsNullOrWhiteSpace(owner) ? DefaultRepoOwner : owner.Trim();
            string r = String.IsNullOrWhiteSpace(repo) ? DefaultRepoName : repo.Trim();
            string b = String.IsNullOrWhiteSpace(branch) ? DefaultBranch : branch.Trim();
            return "https://github.com/" + o + "/" + r + "/archive/refs/heads/" + b + ".zip";
        }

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

        public static string ResolveInstallDirectory(string startDirectory, string runningExePath, string projectDir)
        {
            if (!String.IsNullOrWhiteSpace(projectDir)) return projectDir;
            if (!String.IsNullOrWhiteSpace(runningExePath))
            {
                try
                {
                    string exeDir = Path.GetDirectoryName(Path.GetFullPath(runningExePath));
                    if (!String.IsNullOrEmpty(exeDir)) return exeDir;
                }
                catch { }
            }
            if (!String.IsNullOrWhiteSpace(startDirectory))
            {
                try { return Path.GetFullPath(startDirectory); }
                catch { }
            }
            return null;
        }

        public static InstalledBuildInfo ReadInstalledBuildInfo(string installDir, string runningExePath)
        {
            InstalledBuildInfo info = new InstalledBuildInfo();
            if (!String.IsNullOrWhiteSpace(runningExePath))
            {
                try
                {
                    Assembly current = Assembly.GetExecutingAssembly();
                    string currentLoc = current != null ? current.Location : null;
                    if (!String.IsNullOrEmpty(currentLoc) &&
                        String.Equals(Path.GetFullPath(currentLoc), Path.GetFullPath(runningExePath), StringComparison.OrdinalIgnoreCase))
                    {
                        object[] attrs = current.GetCustomAttributes(typeof(AssemblyMetadataAttribute), false);
                        for (int i = 0; i < attrs.Length; i++)
                        {
                            AssemblyMetadataAttribute meta = attrs[i] as AssemblyMetadataAttribute;
                            if (meta == null || String.IsNullOrEmpty(meta.Key)) continue;
                            if (meta.Key == "RainbowDashCommit" && !String.IsNullOrWhiteSpace(meta.Value))
                                info.Commit = meta.Value.Trim();
                            else if (meta.Key == "RainbowDashBranch" && !String.IsNullOrWhiteSpace(meta.Value))
                                info.Branch = meta.Value.Trim();
                            else if (meta.Key == "RainbowDashReleaseTag" && !String.IsNullOrWhiteSpace(meta.Value))
                                info.ReleaseTag = meta.Value.Trim();
                            else if (meta.Key == "RainbowDashBuiltUtc" && !String.IsNullOrWhiteSpace(meta.Value))
                            {
                                DateTime parsed;
                                if (DateTime.TryParse(meta.Value.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
                                    info.BuiltUtc = parsed;
                            }
                        }
                    }
                }
                catch { }
            }

            if (!String.IsNullOrWhiteSpace(installDir))
            {
                string statePath = Path.Combine(installDir, UpdateStateFileName);
                if (File.Exists(statePath))
                {
                    try
                    {
                        string json = File.ReadAllText(statePath, Encoding.UTF8);
                        Dictionary<string, object> data = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                        if (data != null)
                        {
                            string stateCommit = ReadStringField(data, "commit");
                            string stateBranch = ReadStringField(data, "branch");
                            string stateReleaseTag = ReadStringField(data, "releaseTag");
                            string stateSubject = ReadStringField(data, "subject");
                            string stateCommitUtc = ReadStringField(data, "commitUtc");
                            if (String.IsNullOrEmpty(info.Commit) && !String.IsNullOrEmpty(stateCommit))
                                info.Commit = stateCommit;
                            if (String.IsNullOrEmpty(info.Branch) && !String.IsNullOrEmpty(stateBranch))
                                info.Branch = stateBranch;
                            if (String.IsNullOrEmpty(info.ReleaseTag) && !String.IsNullOrEmpty(stateReleaseTag))
                                info.ReleaseTag = stateReleaseTag;
                            if (String.IsNullOrEmpty(info.Subject) && !String.IsNullOrEmpty(stateSubject))
                                info.Subject = stateSubject;
                            if (!info.BuiltUtc.HasValue && !String.IsNullOrEmpty(stateCommitUtc))
                            {
                                DateTime parsed;
                                if (DateTime.TryParse(stateCommitUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
                                    info.BuiltUtc = parsed;
                            }
                        }
                    }
                    catch { }
                }
            }

            if (!String.IsNullOrEmpty(info.Commit))
                info.ShortCommit = info.Commit.Length > 7 ? info.Commit.Substring(0, 7) : info.Commit;
            if (String.IsNullOrEmpty(info.Branch))
                info.Branch = DefaultBranch;
            return info;
        }

        public static string SerializeUpdateStateJson(string commit, string branch, string subject, DateTime? commitUtc)
        {
            return SerializeUpdateStateJson(commit, branch, subject, commitUtc, "");
        }

        public static string SerializeUpdateStateJson(string commit, string branch, string subject, DateTime? commitUtc, string releaseTag)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["commit"] = commit ?? "";
            payload["branch"] = String.IsNullOrWhiteSpace(branch) ? DefaultBranch : branch.Trim();
            payload["releaseTag"] = releaseTag ?? "";
            payload["subject"] = subject ?? "";
            payload["commitUtc"] = commitUtc.HasValue ? commitUtc.Value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture) : "";
            payload["updatedUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            return new JavaScriptSerializer().Serialize(payload);
        }

        private static string ReadStringField(Dictionary<string, object> data, string key)
        {
            object raw;
            if (data != null && data.TryGetValue(key, out raw) && raw != null)
                return Convert.ToString(raw, CultureInfo.InvariantCulture).Trim();
            return "";
        }

        public static void ResolveGitHubCoordinates(string projectDir, out string owner, out string repo)
        {
            owner = DefaultRepoOwner;
            repo = DefaultRepoName;
            if (String.IsNullOrWhiteSpace(projectDir)) return;
            try
            {
                string configPath = Path.Combine(projectDir, ".git", "config");
                if (!File.Exists(configPath)) return;
                string content = File.ReadAllText(configPath, Encoding.UTF8);
                Match m = RepoHostRegex.Match(content);
                if (m.Success)
                {
                    owner = m.Groups["owner"].Value;
                    repo = m.Groups["repo"].Value;
                }
            }
            catch { }
        }

        public static RemoteReleaseInfo ParseGiteeReleasesJson(string json)
        {
            if (String.IsNullOrWhiteSpace(json)) return null;
            try
            {
                object[] items = new JavaScriptSerializer().DeserializeObject(json) as object[];
                if (items == null || items.Length == 0) return null;

                RemoteReleaseInfo bestStable = null;
                RemoteReleaseInfo bestAny = null;
                for (int i = 0; i < items.Length; i++)
                {
                    Dictionary<string, object> obj = items[i] as Dictionary<string, object>;
                    if (obj == null) continue;
                    string tag = ReadStringField(obj, "tag_name");
                    if (String.IsNullOrEmpty(tag)) continue;

                    RemoteReleaseInfo rel = new RemoteReleaseInfo
                    {
                        TagName = tag,
                        Name = ReadStringField(obj, "name"),
                        Body = ReadStringField(obj, "body"),
                        TargetCommitish = ReadStringField(obj, "target_commitish")
                    };
                    object preRaw;
                    if (obj.TryGetValue("prerelease", out preRaw) && preRaw is bool)
                        rel.Prerelease = (bool)preRaw;

                    string createdText = ReadStringField(obj, "created_at");
                    DateTime parsedDate;
                    if (!String.IsNullOrEmpty(createdText) &&
                        DateTime.TryParse(createdText, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsedDate))
                        rel.CreatedAtUtc = parsedDate;

                    object assetsRaw;
                    if (obj.TryGetValue("assets", out assetsRaw))
                    {
                        object[] assets = assetsRaw as object[];
                        if (assets != null)
                        {
                            for (int a = 0; a < assets.Length; a++)
                            {
                                Dictionary<string, object> asset = assets[a] as Dictionary<string, object>;
                                if (asset == null) continue;
                                string url = ReadStringField(asset, "browser_download_url");
                                string name = ReadStringField(asset, "name");
                                // Only pick uploaded Release attachments (/releases/download/.../*.zip).
                                // Gitee auto-generated /archive/refs/tags/*.zip redirects anonymous clients to /login.
                                if (!String.IsNullOrEmpty(url) &&
                                    url.IndexOf("/releases/download/", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                    (url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
                                {
                                    rel.AttachmentZipUrl = url;
                                    rel.AttachmentName = name;
                                    break;
                                }
                            }
                        }
                    }

                    if (bestAny == null) bestAny = rel;
                    if (!rel.Prerelease && bestStable == null) bestStable = rel;
                    if (!rel.Prerelease && rel.HasDirectZipAttachment)
                    {
                        bestStable = rel;
                        break;
                    }
                }
                return bestStable ?? bestAny;
            }
            catch
            {
                return null;
            }
        }

        public static RemoteCommitEntry[] ParseGiteeCommitsJson(string json)
        {
            if (String.IsNullOrWhiteSpace(json)) return new RemoteCommitEntry[0];
            try
            {
                object[] items = new JavaScriptSerializer().DeserializeObject(json) as object[];
                if (items == null || items.Length == 0) return new RemoteCommitEntry[0];

                List<RemoteCommitEntry> entries = new List<RemoteCommitEntry>();
                for (int i = 0; i < items.Length; i++)
                {
                    Dictionary<string, object> obj = items[i] as Dictionary<string, object>;
                    if (obj == null) continue;
                    string sha = ReadStringField(obj, "sha").ToLowerInvariant();
                    if (sha.Length < 7) continue;

                    string subject = "";
                    DateTime updatedUtc = DateTime.MinValue;
                    object commitRaw;
                    if (obj.TryGetValue("commit", out commitRaw))
                    {
                        Dictionary<string, object> commit = commitRaw as Dictionary<string, object>;
                        if (commit != null)
                        {
                            string message = ReadStringField(commit, "message");
                            if (!String.IsNullOrEmpty(message))
                            {
                                string firstLine = message.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];
                                subject = Regex.Replace(firstLine, @"\s+", " ").Trim();
                            }
                            string dateText = "";
                            object committerRaw;
                            if (commit.TryGetValue("committer", out committerRaw) && committerRaw is Dictionary<string, object>)
                                dateText = ReadStringField((Dictionary<string, object>)committerRaw, "date");
                            if (String.IsNullOrEmpty(dateText))
                            {
                                object authorRaw;
                                if (commit.TryGetValue("author", out authorRaw) && authorRaw is Dictionary<string, object>)
                                    dateText = ReadStringField((Dictionary<string, object>)authorRaw, "date");
                            }
                            DateTime parsed;
                            if (!String.IsNullOrEmpty(dateText) &&
                                DateTime.TryParse(dateText, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
                                updatedUtc = parsed;
                        }
                    }

                    entries.Add(new RemoteCommitEntry
                    {
                        Sha = sha,
                        ShortSha = sha.Length > 7 ? sha.Substring(0, 7) : sha,
                        Subject = subject,
                        UpdatedUtc = updatedUtc
                    });
                }
                return entries.ToArray();
            }
            catch
            {
                return new RemoteCommitEntry[0];
            }
        }

        public static RemoteCommitEntry[] ParseGitHubCommitsAtom(string atomXml)
        {
            if (String.IsNullOrWhiteSpace(atomXml)) return new RemoteCommitEntry[0];
            try
            {
                XmlDocument doc = new XmlDocument();
                doc.XmlResolver = null;
                doc.LoadXml(atomXml);
                XmlNodeList nodes = doc.GetElementsByTagName("entry");
                List<RemoteCommitEntry> entries = new List<RemoteCommitEntry>();
                for (int i = 0; i < nodes.Count; i++)
                {
                    XmlNode node = nodes[i];
                    string idText = "";
                    string titleText = "";
                    string updatedText = "";
                    for (int c = 0; c < node.ChildNodes.Count; c++)
                    {
                        XmlNode child = node.ChildNodes[c];
                        if (child.LocalName == "id") idText = child.InnerText ?? "";
                        else if (child.LocalName == "title") titleText = child.InnerText ?? "";
                        else if (child.LocalName == "updated") updatedText = child.InnerText ?? "";
                    }
                    Match m = CommitShaRegex.Match(idText);
                    if (!m.Success) continue;
                    string sha = m.Groups[1].Value.ToLowerInvariant();
                    DateTime updatedUtc = DateTime.MinValue;
                    DateTime parsed;
                    if (DateTime.TryParse(updatedText.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
                        updatedUtc = parsed;
                    string subject = Regex.Replace(titleText, @"\s+", " ").Trim();
                    entries.Add(new RemoteCommitEntry
                    {
                        Sha = sha,
                        ShortSha = sha.Length > 7 ? sha.Substring(0, 7) : sha,
                        Subject = subject,
                        UpdatedUtc = updatedUtc
                    });
                }
                return entries.ToArray();
            }
            catch
            {
                return new RemoteCommitEntry[0];
            }
        }

        public static bool EvaluateRemoteCommits(
            RemoteCommitEntry[] commits,
            string installedCommit,
            DateTime? installedBuiltUtc,
            DateTime runningExeWriteUtc,
            out int behindCount,
            out string[] subjects)
        {
            behindCount = 0;
            subjects = new string[0];
            if (commits == null || commits.Length == 0) return false;

            string normInstalled = (installedCommit ?? "").Trim().ToLowerInvariant();
            if (!String.IsNullOrEmpty(normInstalled))
            {
                int matchIndex = -1;
                for (int i = 0; i < commits.Length; i++)
                {
                    string remoteSha = commits[i].Sha ?? "";
                    if (remoteSha.StartsWith(normInstalled, StringComparison.OrdinalIgnoreCase) ||
                        normInstalled.StartsWith(remoteSha, StringComparison.OrdinalIgnoreCase))
                    {
                        matchIndex = i;
                        break;
                    }
                }

                if (matchIndex == 0)
                {
                    behindCount = 0;
                    return true;
                }
                if (matchIndex > 0)
                {
                    behindCount = matchIndex;
                    int take = Math.Min(5, matchIndex);
                    subjects = new string[take];
                    for (int i = 0; i < take; i++)
                        subjects[i] = commits[i].ShortSha + " " + commits[i].Subject;
                    return true;
                }

                DateTime refUtc = installedBuiltUtc.HasValue && installedBuiltUtc.Value > DateTime.MinValue
                    ? installedBuiltUtc.Value
                    : runningExeWriteUtc;
                if (refUtc > DateTime.MinValue && commits[0].UpdatedUtc > refUtc.AddMinutes(2))
                {
                    behindCount = commits.Length;
                    int take = Math.Min(5, commits.Length);
                    subjects = new string[take];
                    for (int i = 0; i < take; i++)
                        subjects[i] = commits[i].ShortSha + " " + commits[i].Subject;
                }
                return true;
            }

            if (runningExeWriteUtc > DateTime.MinValue && commits[0].UpdatedUtc > runningExeWriteUtc.AddMinutes(2))
            {
                List<string> newerSubjects = new List<string>();
                int count = 0;
                for (int i = 0; i < commits.Length; i++)
                {
                    if (commits[i].UpdatedUtc > runningExeWriteUtc.AddMinutes(2))
                    {
                        count++;
                        if (newerSubjects.Count < 5)
                            newerSubjects.Add(commits[i].ShortSha + " " + commits[i].Subject);
                    }
                }
                behindCount = Math.Max(1, count);
                subjects = newerSubjects.ToArray();
            }
            return true;
        }

        private static bool IsGiteeReleaseNewer(
            RemoteReleaseInfo release,
            InstalledBuildInfo installed,
            DateTime runningExeWriteUtc,
            RemoteCommitEntry[] giteeCommits,
            int commitBehindCount)
        {
            if (release == null || !release.HasDirectZipAttachment) return false;
            if (!String.IsNullOrEmpty(installed.ReleaseTag) &&
                String.Equals(installed.ReleaseTag, release.TagName, StringComparison.OrdinalIgnoreCase))
                return false;

            string normInstalled = (installed.Commit ?? "").Trim().ToLowerInvariant();
            string targetSha = (release.TargetCommitish ?? "").Trim().ToLowerInvariant();
            if (!String.IsNullOrEmpty(normInstalled) && FullHexShaRegex.IsMatch(targetSha))
            {
                if (targetSha.StartsWith(normInstalled, StringComparison.OrdinalIgnoreCase) ||
                    normInstalled.StartsWith(targetSha, StringComparison.OrdinalIgnoreCase))
                    return false;

                // If both installed commit and release commit appear in Gitee commit history,
                // only treat the release as newer when the release commit is ahead of installed.
                if (giteeCommits != null && giteeCommits.Length > 0)
                {
                    int installedIdx = -1, releaseIdx = -1;
                    for (int i = 0; i < giteeCommits.Length; i++)
                    {
                        string s = giteeCommits[i].Sha ?? "";
                        if (installedIdx < 0 && (s.StartsWith(normInstalled, StringComparison.OrdinalIgnoreCase) || normInstalled.StartsWith(s, StringComparison.OrdinalIgnoreCase)))
                            installedIdx = i;
                        if (releaseIdx < 0 && (s.StartsWith(targetSha, StringComparison.OrdinalIgnoreCase) || targetSha.StartsWith(s, StringComparison.OrdinalIgnoreCase)))
                            releaseIdx = i;
                    }
                    if (installedIdx >= 0 && releaseIdx >= 0)
                        return releaseIdx < installedIdx;
                }
            }

            if (commitBehindCount > 0) return true;
            DateTime refUtc = installed.BuiltUtc.HasValue && installed.BuiltUtc.Value > DateTime.MinValue
                ? installed.BuiltUtc.Value
                : runningExeWriteUtc;
            if (release.CreatedAtUtc > DateTime.MinValue && refUtc > DateTime.MinValue)
                return release.CreatedAtUtc > refUtc.AddMinutes(2);
            return false;
        }

        private static void EnsureTls12()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            }
            catch { }
        }

        private static string FetchRemoteText(string url, string acceptHeader, out string error)
        {
            error = "";
            if (RemoteTextFetcherOverride != null)
            {
                try
                {
                    string custom = RemoteTextFetcherOverride(url);
                    if (String.IsNullOrWhiteSpace(custom))
                        error = "未获取到远程更新信息";
                    return custom;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    return null;
                }
            }
            if (RemoteAtomFetcherOverride != null)
            {
                // Backwards-compatible offline test seam: fail non-GitHub URLs cleanly so
                // legacy GitHub-Atom-only unit tests fall through directly to their mock.
                if (url.IndexOf("github.com", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    error = "gitee skipped in atom-only mock";
                    return null;
                }
                try
                {
                    string custom = RemoteAtomFetcherOverride(url);
                    if (String.IsNullOrWhiteSpace(custom))
                        error = "未获取到远程更新信息";
                    return custom;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    return null;
                }
            }

            try
            {
                EnsureTls12();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = "RainbowDashDesktop/1.0";
                if (!String.IsNullOrEmpty(acceptHeader)) req.Accept = acceptHeader;
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;
                req.AllowAutoRedirect = true;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream stream = resp.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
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
            int localAheadCount = 0,
            bool usesArchiveUpdate = false,
            string installDir = null,
            string remoteLatestCommit = null,
            string remoteLatestSubject = null,
            DateTime? remoteLatestCommitUtc = null,
            string remoteArchiveUrl = null,
            string remoteSource = null,
            string remoteReleaseTag = null,
            bool isGiteeReleaseAttachment = false,
            string installedCommit = null,
            string installedReleaseTag = null,
            string repoOwner = null,
            string repoName = null,
            string remoteWebUrl = null)
        {
            ProjectUpdateReport report = new ProjectUpdateReport
            {
                ProjectDirectory = projectDir,
                InstallDirectory = ResolveInstallDirectory(installDir, runningExePath, projectDir),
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
                RemoteSubjects = remoteSubjects ?? new string[0],
                UsesArchiveUpdate = usesArchiveUpdate,
                RemoteSource = remoteSource ?? "",
                RepoOwner = String.IsNullOrWhiteSpace(repoOwner) ? DefaultRepoOwner : repoOwner.Trim(),
                RepoName = String.IsNullOrWhiteSpace(repoName) ? DefaultRepoName : repoName.Trim(),
                InstalledCommit = installedCommit ?? "",
                InstalledReleaseTag = installedReleaseTag ?? "",
                RemoteReleaseTag = remoteReleaseTag ?? "",
                RemoteLatestCommit = remoteLatestCommit ?? "",
                RemoteLatestSubject = remoteLatestSubject ?? "",
                RemoteLatestCommitUtc = remoteLatestCommitUtc,
                RemoteArchiveUrl = remoteArchiveUrl ?? "",
                IsGiteeReleaseAttachment = isGiteeReleaseAttachment,
                RemoteWebUrl = remoteWebUrl ?? ""
            };

            if (String.IsNullOrWhiteSpace(projectDir) && !remoteChecked)
            {
                report.Status = ProjectUpdateStatus.NotAProjectDirectory;
                return report;
            }

            report.HasNewerLocalCommit = !String.IsNullOrWhiteSpace(projectDir) &&
                headCommitUtc.HasValue && headCommitUtc.Value > runningExeWriteUtc.AddSeconds(2);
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
            return Check(startDirectory, runningExePath, true);
        }

        public static ProjectUpdateReport Check(string startDirectory, string runningExePath, bool allowHttpFallback)
        {
            string projectDir = FindProjectRoot(startDirectory);
            string installDir = ResolveInstallDirectory(startDirectory, runningExePath, projectDir);
            DateTime exeWriteUtc = !String.IsNullOrWhiteSpace(runningExePath) && File.Exists(runningExePath)
                ? File.GetLastWriteTimeUtc(runningExePath)
                : DateTime.MinValue;

            InstalledBuildInfo installed = ReadInstalledBuildInfo(installDir, runningExePath);
            string[] modifiedLocalFiles = !String.IsNullOrEmpty(projectDir)
                ? CollectNewerProjectFiles(projectDir, exeWriteUtc)
                : new string[0];
            string branch = installed.Branch;
            string headHash = installed.ShortCommit;
            string headSubject = installed.Subject;
            DateTime? headCommitUtc = null;
            bool dirty = false;
            bool remoteChecked = false;
            string remoteError = "";
            int localAhead = 0;
            int remoteBehind = 0;
            string[] remoteSubjects = new string[0];
            bool usesArchiveUpdate = false;
            string remoteSource = "";
            string remoteReleaseTag = "";
            bool isGiteeReleaseAttachment = false;
            string remoteLatestCommit = "";
            string remoteLatestSubject = "";
            DateTime? remoteLatestCommitUtc = null;
            string remoteArchiveUrl = "";
            string owner, repo;
            ResolveGitHubCoordinates(projectDir, out owner, out repo);
            string remoteWebUrl = BuildGiteeReleasesWebUrl(owner, repo);

            bool checkedWithGit = false;
            if (!String.IsNullOrEmpty(projectDir))
            {
                string gitEntry = Path.Combine(projectDir, ".git");
                if (Directory.Exists(gitEntry) || File.Exists(gitEntry))
                {
                    string outText, errText;
                    if (RunProcess("git", "--version", projectDir, 4000, out outText, out errText) == 0)
                    {
                        checkedWithGit = true;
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
                                    string revOut, revErr;
                                    if (RunProcess("git", "rev-parse @{u}", projectDir, 4000, out revOut, out revErr) == 0)
                                        remoteLatestCommit = revOut.Trim();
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
            }

            if (!checkedWithGit)
            {
                if (allowHttpFallback)
                {
                    string targetBranch = String.IsNullOrWhiteSpace(branch) ? DefaultBranch : branch;
                    string giteeErr = "";
                    string githubErr = "";

                    // 1. Gitee first (fast domestic China connectivity, no login needed for API v5 & Release attachments).
                    string relErr;
                    string giteeRelJson = FetchRemoteText(BuildGiteeReleasesApiUrl(owner, repo), "application/json", out relErr);
                    RemoteReleaseInfo giteeRelease = ParseGiteeReleasesJson(giteeRelJson);

                    string giteeCommitsErr;
                    string giteeCommitsJson = FetchRemoteText(BuildGiteeCommitsApiUrl(owner, repo, targetBranch), "application/json", out giteeCommitsErr);
                    RemoteCommitEntry[] giteeCommits = ParseGiteeCommitsJson(giteeCommitsJson);

                    if (giteeCommits.Length > 0)
                    {
                        int commitBehind;
                        string[] commitSubjects;
                        if (EvaluateRemoteCommits(giteeCommits, installed.Commit, installed.BuiltUtc, exeWriteUtc, out commitBehind, out commitSubjects))
                        {
                            remoteChecked = true;
                            usesArchiveUpdate = true;
                            remoteSource = "Gitee";
                            remoteLatestCommit = giteeCommits[0].Sha;
                            remoteLatestSubject = giteeCommits[0].Subject;
                            remoteLatestCommitUtc = giteeCommits[0].UpdatedUtc > DateTime.MinValue ? (DateTime?)giteeCommits[0].UpdatedUtc : null;

                            if (IsGiteeReleaseNewer(giteeRelease, installed, exeWriteUtc, giteeCommits, commitBehind))
                            {
                                remoteBehind = Math.Max(1, commitBehind);
                                remoteReleaseTag = giteeRelease.TagName;
                                isGiteeReleaseAttachment = true;
                                remoteArchiveUrl = giteeRelease.AttachmentZipUrl;
                                List<string> mergedSubjects = new List<string>();
                                if (!String.IsNullOrEmpty(giteeRelease.Name))
                                    mergedSubjects.Add(giteeRelease.TagName + " " + giteeRelease.Name);
                                for (int i = 0; i < commitSubjects.Length && mergedSubjects.Count < 5; i++)
                                    mergedSubjects.Add(commitSubjects[i]);
                                if (mergedSubjects.Count == 0)
                                    mergedSubjects.Add(giteeRelease.TagName + " " + (giteeCommits[0].Subject ?? ""));
                                remoteSubjects = mergedSubjects.ToArray();
                            }
                            else
                            {
                                remoteBehind = commitBehind;
                                remoteSubjects = commitSubjects;
                                remoteArchiveUrl = BuildArchiveZipUrl(owner, repo, targetBranch);
                            }

                            if (String.IsNullOrEmpty(headHash) && remoteBehind == 0)
                            {
                                headHash = giteeCommits[0].ShortSha;
                                headSubject = giteeCommits[0].Subject;
                            }
                        }
                    }
                    else if (giteeRelease != null && giteeRelease.HasDirectZipAttachment)
                    {
                        remoteChecked = true;
                        usesArchiveUpdate = true;
                        remoteSource = "Gitee";
                        if (IsGiteeReleaseNewer(giteeRelease, installed, exeWriteUtc, null, 0))
                        {
                            remoteBehind = 1;
                            remoteReleaseTag = giteeRelease.TagName;
                            isGiteeReleaseAttachment = true;
                            remoteArchiveUrl = giteeRelease.AttachmentZipUrl;
                            remoteLatestCommit = FullHexShaRegex.IsMatch(giteeRelease.TargetCommitish ?? "") ? giteeRelease.TargetCommitish.ToLowerInvariant() : "";
                            remoteLatestSubject = String.IsNullOrEmpty(giteeRelease.Name) ? giteeRelease.TagName : giteeRelease.Name;
                            remoteLatestCommitUtc = giteeRelease.CreatedAtUtc > DateTime.MinValue ? (DateTime?)giteeRelease.CreatedAtUtc : null;
                            remoteSubjects = new string[] { giteeRelease.TagName + (String.IsNullOrEmpty(giteeRelease.Name) ? "" : " " + giteeRelease.Name) };
                        }
                    }
                    else
                    {
                        giteeErr = !String.IsNullOrEmpty(giteeCommitsErr) ? giteeCommitsErr : relErr;
                    }

                    // 2. Automatic GitHub Atom fallback when Gitee is unreachable.
                    if (!remoteChecked)
                    {
                        string feedUrl = BuildAtomFeedUrl(owner, repo, targetBranch);
                        string atomXml = FetchRemoteText(feedUrl, "application/atom+xml, application/xml, text/xml", out githubErr);
                        RemoteCommitEntry[] commits = ParseGitHubCommitsAtom(atomXml);
                        if (commits.Length > 0 &&
                            EvaluateRemoteCommits(commits, installed.Commit, installed.BuiltUtc, exeWriteUtc, out remoteBehind, out remoteSubjects))
                        {
                            remoteChecked = true;
                            usesArchiveUpdate = true;
                            remoteSource = "GitHub";
                            remoteLatestCommit = commits[0].Sha;
                            remoteLatestSubject = commits[0].Subject;
                            remoteLatestCommitUtc = commits[0].UpdatedUtc > DateTime.MinValue ? (DateTime?)commits[0].UpdatedUtc : null;
                            remoteArchiveUrl = BuildArchiveZipUrl(owner, repo, targetBranch);
                            if (String.IsNullOrEmpty(headHash) && remoteBehind == 0)
                            {
                                headHash = commits[0].ShortSha;
                                headSubject = commits[0].Subject;
                            }
                        }
                        else
                        {
                            remoteError = !String.IsNullOrEmpty(githubErr)
                                ? ("Gitee(" + (String.IsNullOrEmpty(giteeErr) ? "无响应" : giteeErr) + ")；GitHub(" + githubErr + ")")
                                : (!String.IsNullOrEmpty(giteeErr) ? giteeErr : "未能解析远程更新列表，请稍后重试");
                        }
                    }
                }
                else if (!String.IsNullOrEmpty(projectDir))
                {
                    string gitEntry = Path.Combine(projectDir, ".git");
                    remoteError = (Directory.Exists(gitEntry) || File.Exists(gitEntry))
                        ? "未检测到 Git，无法检查远程仓库更新，仅完成本地源码检测"
                        : "当前目录不是 Git 仓库（例如通过 ZIP 下载），无法检查远程更新，仅完成本地源码检测";
                }
            }

            return Evaluate(projectDir, runningExePath, exeWriteUtc, branch, headHash, headSubject, headCommitUtc,
                dirty, modifiedLocalFiles, remoteChecked, remoteError, remoteBehind, remoteSubjects, localAhead,
                usesArchiveUpdate, installDir, remoteLatestCommit, remoteLatestSubject, remoteLatestCommitUtc,
                remoteArchiveUrl, remoteSource, remoteReleaseTag, isGiteeReleaseAttachment, installed.Commit,
                installed.ReleaseTag, owner, repo, remoteWebUrl);
        }

        public static bool CanWriteToDirectory(string directory, out string error)
        {
            error = "";
            if (String.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                error = "未找到程序安装目录。";
                return false;
            }
            string probe = Path.Combine(directory, ".rainbow-write-probe-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(probe, "ok", Encoding.UTF8);
                File.Delete(probe);
                return true;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(probe)) File.Delete(probe); } catch { }
                error = "当前目录没有写入权限（" + ex.Message + "），建议把云宝文件夹移动到桌面或文档目录后再自动更新。";
                return false;
            }
        }

        public static string FindDotNetCompiler()
        {
            string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (String.IsNullOrEmpty(windir)) windir = Environment.GetEnvironmentVariable("WINDIR") ?? @"C:\Windows";
            string[] candidates = new string[] {
                Path.Combine(windir, @"Microsoft.NET\Framework64\v4.0.30319\csc.exe"),
                Path.Combine(windir, @"Microsoft.NET\Framework\v4.0.30319\csc.exe")
            };
            for (int i = 0; i < candidates.Length; i++)
                if (File.Exists(candidates[i])) return candidates[i];
            return null;
        }

        public static bool IsValidZipFile(string filePath)
        {
            try
            {
                if (!File.Exists(filePath)) return false;
                byte[] header = new byte[4];
                using (FileStream fs = File.OpenRead(filePath))
                {
                    if (fs.Read(header, 0, 4) < 2) return false;
                }
                return header[0] == 0x50 && header[1] == 0x4B; // "PK"
            }
            catch { return false; }
        }

        public static bool TryStageGiteeIncrementalUpdate(
            ProjectUpdateReport report,
            Action<string> reportProgress,
            out string stagingRoot,
            out string builtRoot,
            out string error)
        {
            stagingRoot = null;
            builtRoot = null;
            error = "";
            if (report == null || String.IsNullOrEmpty(report.InstalledCommit) || String.IsNullOrEmpty(report.RemoteLatestCommit) ||
                String.IsNullOrEmpty(report.InstallDirectory))
            {
                error = "缺少增量对比所需提交号";
                return false;
            }

            string compareUrl = BuildGiteeCompareApiUrl(report.RepoOwner, report.RepoName, report.InstalledCommit, report.RemoteLatestCommit);
            string cmpErr;
            if (reportProgress != null) reportProgress("正在从 Gitee 检查增量文件…");
            string cmpJson = FetchRemoteText(compareUrl, "application/json", out cmpErr);
            if (String.IsNullOrEmpty(cmpJson))
            {
                error = "无法读取 Gitee 变更清单：" + cmpErr;
                return false;
            }

            Dictionary<string, object> cmpObj;
            try
            {
                cmpObj = new JavaScriptSerializer().DeserializeObject(cmpJson) as Dictionary<string, object>;
            }
            catch (Exception ex)
            {
                error = "解析 Gitee 变更清单失败：" + ex.Message;
                return false;
            }
            object filesRaw;
            object[] files = (cmpObj != null && cmpObj.TryGetValue("files", out filesRaw)) ? filesRaw as object[] : null;
            if (files == null || files.Length == 0 || files.Length > MaxGiteeIncrementalFiles)
            {
                error = files != null && files.Length > MaxGiteeIncrementalFiles
                    ? "本次更新文件较多（" + files.Length.ToString(CultureInfo.InvariantCulture) + " 个），将改用完整包更新"
                    : "未找到可增量的文件变更";
                return false;
            }

            bool needsCodeBuild = false;
            List<KeyValuePair<string, string>> toDownload = new List<KeyValuePair<string, string>>();
            for (int i = 0; i < files.Length; i++)
            {
                Dictionary<string, object> f = files[i] as Dictionary<string, object>;
                if (f == null) continue;
                string status = ReadStringField(f, "status");
                string filename = ReadStringField(f, "filename").Replace('\\', '/').TrimStart('/');
                string blobSha = ReadStringField(f, "sha");
                if (String.IsNullOrEmpty(filename) || filename.Contains("..")) continue;
                if (status == "removed") continue;
                if (filename.StartsWith("src/", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(filename, "build.ps1", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(filename, "RainbowDash.manifest", StringComparison.OrdinalIgnoreCase))
                    needsCodeBuild = true;

                bool relevant = filename.StartsWith("assets/", StringComparison.OrdinalIgnoreCase) ||
                    filename.StartsWith("src/", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(filename, "build.ps1", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(filename, "build.bat", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(filename, "RainbowDash.exe.config", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(filename, "RainbowDash.manifest", StringComparison.OrdinalIgnoreCase);
                if (relevant)
                {
                    if (String.IsNullOrEmpty(blobSha)) { error = "缺少文件校验值：" + filename; return false; }
                    toDownload.Add(new KeyValuePair<string, string>(filename, blobSha));
                }
            }

            if (needsCodeBuild && (String.IsNullOrEmpty(report.ProjectDirectory) || !File.Exists(Path.Combine(report.ProjectDirectory, "build.ps1"))))
            {
                error = "本地无源码目录，代码更新需要完整发行包";
                return false;
            }

            stagingRoot = Path.Combine(Path.GetTempPath(), "RainbowDashGiteeInc-" + Guid.NewGuid().ToString("N"));
            builtRoot = Path.Combine(stagingRoot, "stage");
            try
            {
                Directory.CreateDirectory(builtRoot);
                if (needsCodeBuild)
                {
                    CopyDirectoryRecursive(Path.Combine(report.ProjectDirectory, "src"), Path.Combine(builtRoot, "src"));
                    foreach (string rootFile in new string[] { "build.ps1", "build.bat", "RainbowDash.exe.config", "RainbowDash.manifest" })
                    {
                        string srcFile = Path.Combine(report.ProjectDirectory, rootFile);
                        if (File.Exists(srcFile)) File.Copy(srcFile, Path.Combine(builtRoot, rootFile), true);
                    }
                    string ico = Path.Combine(report.ProjectDirectory, "assets", "rainbow.ico");
                    if (File.Exists(ico))
                    {
                        Directory.CreateDirectory(Path.Combine(builtRoot, "assets"));
                        File.Copy(ico, Path.Combine(builtRoot, "assets", "rainbow.ico"), true);
                    }
                }
                else
                {
                    string existingExe = Path.Combine(report.InstallDirectory, "RainbowDash.exe");
                    if (!File.Exists(existingExe)) { error = "未找到当前可执行文件"; return false; }
                    File.Copy(existingExe, Path.Combine(builtRoot, "RainbowDash.exe"), true);
                }

                for (int i = 0; i < toDownload.Count; i++)
                {
                    if (reportProgress != null)
                    {
                        int pct = (int)Math.Round(((i + 1) * 100.0) / Math.Max(1, toDownload.Count));
                        reportProgress("正在从 Gitee 更新 " + pct.ToString(CultureInfo.InvariantCulture) + "%");
                    }
                    string relPath = toDownload[i].Key;
                    string blobSha = toDownload[i].Value;
                    string blobErr;
                    string blobJson = FetchRemoteText(BuildGiteeBlobApiUrl(report.RepoOwner, report.RepoName, blobSha), "application/json", out blobErr);
                    if (String.IsNullOrEmpty(blobJson)) { error = "下载文件失败：" + relPath; return false; }
                    Dictionary<string, object> blobObj = new JavaScriptSerializer().DeserializeObject(blobJson) as Dictionary<string, object>;
                    string contentB64 = ReadStringField(blobObj, "content").Replace("\r", "").Replace("\n", "");
                    byte[] bytes = Convert.FromBase64String(contentB64);
                    string dstPath = Path.Combine(builtRoot, relPath.Replace('/', Path.DirectorySeparatorChar));
                    string parent = Path.GetDirectoryName(dstPath);
                    if (!String.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
                    File.WriteAllBytes(dstPath, bytes);
                }

                if (needsCodeBuild)
                {
                    if (reportProgress != null) reportProgress("正在编译新版…");
                    string buildErr;
                    if (!CompileStagedProject(builtRoot, report.RemoteLatestCommit, report.Branch, report.RemoteReleaseTag, out buildErr))
                    {
                        error = buildErr;
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                try { if (Directory.Exists(stagingRoot)) Directory.Delete(stagingRoot, true); } catch { }
                stagingRoot = null;
                builtRoot = null;
                return false;
            }
        }

        private static void CopyDirectoryRecursive(string srcDir, string dstDir)
        {
            if (!Directory.Exists(srcDir)) return;
            Directory.CreateDirectory(dstDir);
            string normSrc = Path.GetFullPath(srcDir).TrimEnd('\\') + "\\";
            string[] files = Directory.GetFiles(srcDir, "*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                string rel = files[i].Substring(normSrc.Length);
                string dst = Path.Combine(dstDir, rel);
                string parent = Path.GetDirectoryName(dst);
                if (!String.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
                File.Copy(files[i], dst, true);
            }
        }

        public static bool StageArchiveUpdate(
            string archiveUrlOrPath,
            string targetCommit,
            string targetBranch,
            Action<string> reportProgress,
            out string stagingRoot,
            out string builtRoot,
            out string error)
        {
            return StageArchiveUpdate(archiveUrlOrPath, targetCommit, targetBranch, "", reportProgress, out stagingRoot, out builtRoot, out error);
        }

        public static bool StageArchiveUpdate(
            string archiveUrlOrPath,
            string targetCommit,
            string targetBranch,
            string targetReleaseTag,
            Action<string> reportProgress,
            out string stagingRoot,
            out string builtRoot,
            out string error)
        {
            stagingRoot = Path.Combine(Path.GetTempPath(), "RainbowDashStage-" + Guid.NewGuid().ToString("N"));
            builtRoot = null;
            error = "";
            try
            {
                Directory.CreateDirectory(stagingRoot);
                string zipPath = Path.Combine(stagingRoot, "update.zip");
                if (reportProgress != null) reportProgress("正在下载新版…");

                if (File.Exists(archiveUrlOrPath))
                {
                    File.Copy(archiveUrlOrPath, zipPath, true);
                }
                else
                {
                    EnsureTls12();
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(archiveUrlOrPath);
                    req.Method = "GET";
                    req.UserAgent = "RainbowDashDesktop/1.0";
                    req.Timeout = 20000;
                    req.ReadWriteTimeout = 30000;
                    req.AllowAutoRedirect = true;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream src = resp.GetResponseStream())
                    using (FileStream dst = File.Create(zipPath))
                    {
                        long total = resp.ContentLength;
                        byte[] buffer = new byte[65536];
                        long received = 0;
                        int lastPct = -1;
                        long lastMb = -1;
                        int read;
                        while ((read = src.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            dst.Write(buffer, 0, read);
                            received += read;
                            if (reportProgress != null)
                            {
                                if (total > 0)
                                {
                                    int pct = (int)Math.Min(100, (received * 100L) / total);
                                    if (pct != lastPct)
                                    {
                                        lastPct = pct;
                                        reportProgress("正在下载新版 " + pct.ToString(CultureInfo.InvariantCulture) + "%");
                                    }
                                }
                                else
                                {
                                    long mbTenth = received / 104858L;
                                    if (mbTenth != lastMb)
                                    {
                                        lastMb = mbTenth;
                                        double mb = received / 1048576.0;
                                        reportProgress("正在下载新版 " + mb.ToString("0.0", CultureInfo.InvariantCulture) + " MB");
                                    }
                                }
                            }
                        }
                    }
                }

                if (!IsValidZipFile(zipPath))
                {
                    error = "下载到的文件不是有效的 ZIP 压缩包（可能遇到了登录页或网络拦截）。";
                    return false;
                }

                if (reportProgress != null) reportProgress("正在解压新版…");
                string extractDir = Path.Combine(stagingRoot, "extracted");
                ZipFile.ExtractToDirectory(zipPath, extractDir);

                // Format 1: Prebuilt release package (RainbowDash.exe + assets/ ready to run, zero compile needed!).
                string prebuiltRoot = FindExtractedPrebuiltRoot(extractDir);
                if (!String.IsNullOrEmpty(prebuiltRoot))
                {
                    builtRoot = prebuiltRoot;
                    return true;
                }

                // Format 2: Source archive package (build.ps1 + src/ -> compile using Windows built-in csc.exe).
                builtRoot = FindExtractedProjectRoot(extractDir);
                if (String.IsNullOrEmpty(builtRoot))
                {
                    error = "下载的更新包既未包含预编译的 RainbowDash.exe，也缺少 build.ps1 与 src/ 目录。";
                    return false;
                }

                if (reportProgress != null) reportProgress("正在编译新版…");
                string buildErr;
                if (!CompileStagedProject(builtRoot, targetCommit, targetBranch, targetReleaseTag, out buildErr))
                {
                    error = buildErr;
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool CompileStagedProject(string builtRoot, string targetCommit, string targetBranch, string targetReleaseTag, out string error)
        {
            error = "";
            if (FindDotNetCompiler() == null)
            {
                error = "未找到 Windows 内置 .NET 编译器（csc.exe），无法在本地完成更新编译。";
                return false;
            }
            string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            string buildScript = Path.Combine(builtRoot, "build.ps1");
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = File.Exists(powershell) ? powershell : "powershell.exe",
                Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + buildScript + "\"",
                WorkingDirectory = builtRoot,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.EnvironmentVariables["RAINBOW_BUILD_COMMIT"] = targetCommit ?? "";
            psi.EnvironmentVariables["RAINBOW_BUILD_BRANCH"] = String.IsNullOrWhiteSpace(targetBranch) ? DefaultBranch : targetBranch.Trim();
            psi.EnvironmentVariables["RAINBOW_BUILD_RELEASE_TAG"] = targetReleaseTag ?? "";

            using (Process proc = Process.Start(psi))
            {
                if (proc == null) { error = "无法启动本地编译进程。"; return false; }
                StringBuilder outBuf = new StringBuilder();
                StringBuilder errBuf = new StringBuilder();
                proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) outBuf.AppendLine(e.Data); };
                proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) errBuf.AppendLine(e.Data); };
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                if (!proc.WaitForExit(120000))
                {
                    try { proc.Kill(); } catch { }
                    error = "新版编译超时，已保留原版本。";
                    return false;
                }
                proc.WaitForExit();
                if (proc.ExitCode != 0)
                {
                    string details = (errBuf.ToString() + "\n" + outBuf.ToString()).Trim();
                    error = "新版编译失败：" + (details.Length > 400 ? details.Substring(0, 400) : details);
                    return false;
                }
            }

            string builtExe = Path.Combine(builtRoot, "RainbowDash.exe");
            if (!File.Exists(builtExe) || new FileInfo(builtExe).Length <= 0)
            {
                error = "编译完成但未生成有效的 RainbowDash.exe。";
                return false;
            }
            return true;
        }

        private static string FindExtractedPrebuiltRoot(string extractDir)
        {
            if (IsPrebuiltDir(extractDir)) return extractDir;
            string[] children = Directory.GetDirectories(extractDir);
            for (int i = 0; i < children.Length; i++)
                if (IsPrebuiltDir(children[i])) return children[i];
            return null;
        }

        private static bool IsPrebuiltDir(string dir)
        {
            string exe = Path.Combine(dir, "RainbowDash.exe");
            return File.Exists(exe) && new FileInfo(exe).Length > 0 && Directory.Exists(Path.Combine(dir, "assets"));
        }

        private static string FindExtractedProjectRoot(string extractDir)
        {
            if (File.Exists(Path.Combine(extractDir, "build.ps1")) && Directory.Exists(Path.Combine(extractDir, "src")))
                return extractDir;
            string[] children = Directory.GetDirectories(extractDir);
            for (int i = 0; i < children.Length; i++)
            {
                if (File.Exists(Path.Combine(children[i], "build.ps1")) && Directory.Exists(Path.Combine(children[i], "src")))
                    return children[i];
            }
            return null;
        }

        public static string BuildStagedSwapScript(
            int waitProcessId,
            string installDir,
            string stagingRoot,
            string builtRoot,
            bool syncSourceFiles,
            string stateJsonContent,
            string logPath)
        {
            string safeInstall = EscapeSingleQuoted(installDir ?? "");
            string safeStaging = EscapeSingleQuoted(stagingRoot ?? "");
            string safeBuilt = EscapeSingleQuoted(builtRoot ?? "");
            string safeLog = EscapeSingleQuoted(logPath ?? "");
            string safeState = EscapeSingleQuoted(stateJsonContent ?? "");
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendFormat(CultureInfo.InvariantCulture, "$waitPid = {0}\r\n", Math.Max(0, waitProcessId));
            sb.AppendFormat(CultureInfo.InvariantCulture, "$installDir = '{0}'\r\n", safeInstall);
            sb.AppendFormat(CultureInfo.InvariantCulture, "$stagingRoot = '{0}'\r\n", safeStaging);
            sb.AppendFormat(CultureInfo.InvariantCulture, "$builtRoot = '{0}'\r\n", safeBuilt);
            sb.AppendFormat(CultureInfo.InvariantCulture, "$logPath = '{0}'\r\n", safeLog);
            sb.AppendFormat(CultureInfo.InvariantCulture, "$syncSource = ${0}\r\n", syncSourceFiles ? "true" : "false");
            sb.AppendFormat(CultureInfo.InvariantCulture, "$stateJson = '{0}'\r\n", safeState);
            sb.AppendLine("$exePath = Join-Path $installDir 'RainbowDash.exe'");
            sb.AppendLine("$backupExe = Join-Path $installDir 'RainbowDash.exe.bak'");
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
            sb.AppendLine("function Copy-DirectoryMerge([string]$sourceDir, [string]$targetDir) {");
            sb.AppendLine("    if (-not (Test-Path -LiteralPath $sourceDir)) { return }");
            sb.AppendLine("    if (-not (Test-Path -LiteralPath $targetDir)) { New-Item -ItemType Directory -Path $targetDir -Force | Out-Null }");
            sb.AppendLine("    $sourceRoot = [System.IO.Path]::GetFullPath($sourceDir).TrimEnd('\\') + '\\'");
            sb.AppendLine("    Get-ChildItem -LiteralPath $sourceDir -Recurse -File | ForEach-Object {");
            sb.AppendLine("        $rel = $_.FullName.Substring($sourceRoot.Length)");
            sb.AppendLine("        $dst = Join-Path $targetDir $rel");
            sb.AppendLine("        $dstParent = Split-Path -Parent $dst");
            sb.AppendLine("        if ($dstParent -and -not (Test-Path -LiteralPath $dstParent)) { New-Item -ItemType Directory -Path $dstParent -Force | Out-Null }");
            sb.AppendLine("        Copy-Item -LiteralPath $_.FullName -Destination $dst -Force");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            sb.AppendLine("try {");
            sb.AppendLine("    if ($waitPid -gt 0) {");
            sb.AppendLine("        for ($i = 0; $i -lt 60; $i++) {");
            sb.AppendLine("            if (-not (Get-Process -Id $waitPid -ErrorAction SilentlyContinue)) { break }");
            sb.AppendLine("            Start-Sleep -Milliseconds 250");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("    Start-Sleep -Milliseconds 300");
            sb.AppendLine("    Write-UpdateLog 'Swapping staged RainbowDash update into place...'");
            sb.AppendLine("    $newExe = Join-Path $builtRoot 'RainbowDash.exe'");
            sb.AppendLine("    if (-not (Test-Path -LiteralPath $newExe)) { throw 'Staged RainbowDash.exe not found.' }");
            sb.AppendLine("    if (Test-Path -LiteralPath $exePath) { Copy-Item -LiteralPath $exePath -Destination $backupExe -Force }");
            sb.AppendLine("    Copy-Item -LiteralPath $newExe -Destination $exePath -Force");
            sb.AppendLine("    foreach ($cfg in @('RainbowDash.exe.config', 'RainbowDash.manifest')) {");
            sb.AppendLine("        $srcCfg = Join-Path $builtRoot $cfg");
            sb.AppendLine("        if (Test-Path -LiteralPath $srcCfg) { Copy-Item -LiteralPath $srcCfg -Destination (Join-Path $installDir $cfg) -Force }");
            sb.AppendLine("    }");
            sb.AppendLine("    Copy-DirectoryMerge (Join-Path $builtRoot 'assets') (Join-Path $installDir 'assets')");
            sb.AppendLine("    if ($syncSource) {");
            sb.AppendLine("        foreach ($sub in @('src', 'docs', 'tests')) {");
            sb.AppendLine("            Copy-DirectoryMerge (Join-Path $builtRoot $sub) (Join-Path $installDir $sub)");
            sb.AppendLine("        }");
            sb.AppendLine("        foreach ($doc in @('build.ps1', 'build.bat', 'package-release.ps1', 'package-release.bat', 'README.md', 'CHANGELOG.md', 'CREDITS.md')) {");
            sb.AppendLine("            $srcDoc = Join-Path $builtRoot $doc");
            sb.AppendLine("            if (Test-Path -LiteralPath $srcDoc) { Copy-Item -LiteralPath $srcDoc -Destination (Join-Path $installDir $doc) -Force }");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("    $pkgState = Join-Path $builtRoot '.rainbow-update.json'");
            sb.AppendLine("    if (Test-Path -LiteralPath $pkgState) {");
            sb.AppendLine("        Copy-Item -LiteralPath $pkgState -Destination (Join-Path $installDir '.rainbow-update.json') -Force");
            sb.AppendLine("    } elseif ($stateJson) {");
            sb.AppendLine("        Set-Content -LiteralPath (Join-Path $installDir '.rainbow-update.json') -Value $stateJson -Encoding utf8");
            sb.AppendLine("    }");
            sb.AppendLine("    if (Test-Path -LiteralPath $backupExe) { Remove-Item -LiteralPath $backupExe -Force -ErrorAction SilentlyContinue }");
            sb.AppendLine("    Write-UpdateLog 'Relaunching updated RainbowDash.exe.'");
            sb.AppendLine("    Start-Process -FilePath $exePath -WorkingDirectory $installDir");
            sb.AppendLine("} catch {");
            sb.AppendLine("    $err = $_.Exception.Message");
            sb.AppendLine("    Write-UpdateLog ('ERROR: ' + $err)");
            sb.AppendLine("    try {");
            sb.AppendLine("        if (Test-Path -LiteralPath $backupExe) { Copy-Item -LiteralPath $backupExe -Destination $exePath -Force }");
            sb.AppendLine("    } catch { }");
            sb.AppendLine("    if (Test-Path -LiteralPath $exePath) { Start-Process -FilePath $exePath -WorkingDirectory $installDir }");
            sb.AppendLine("    Show-UpdateError ('自动更新未能完成，已重新启动原版本。' + [Environment]::NewLine + [Environment]::NewLine + $err + [Environment]::NewLine + '日志：' + $logPath)");
            sb.AppendLine("} finally {");
            sb.AppendLine("    try { if ($stagingRoot -and (Test-Path -LiteralPath $stagingRoot)) { Remove-Item -LiteralPath $stagingRoot -Recurse -Force -ErrorAction SilentlyContinue } } catch { }");
            sb.AppendLine("    try { Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue } catch { }");
            sb.AppendLine("}");
            return sb.ToString();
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
        private bool updateInstallInProgress;
        private string activeUpdateProgressText;
        private ProjectUpdateReport availableUpdateReport;
        private string dismissedUpdateKey;
        private DispatcherTimer autoUpdateTimer;
        private Border updateBadge;
        private TextBlock updateBadgeText;
        private MenuItem contextCheckUpdateItem;
        private System.Windows.Forms.ToolStripMenuItem trayCheckUpdateItem;

        private bool HasPendingUpdatePrompt
        {
            get
            {
                return availableUpdateReport != null &&
                    availableUpdateReport.CanAutoUpdate &&
                    !updateInstallInProgress &&
                    !String.Equals(dismissedUpdateKey, availableUpdateReport.UpdateKey, StringComparison.Ordinal);
            }
        }

        private void InitializeUpdateBadge()
        {
            updateBadge = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = Brush("#F2172844"),
                BorderBrush = Brush("#FF55C6FF"),
                BorderThickness = new Thickness(1.2),
                Padding = new Thickness(9, 3, 10, 4),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 0, 0),
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed
            };
            StackPanel inner = new StackPanel { Orientation = Orientation.Horizontal };
            inner.Children.Add(new TextBlock
            {
                Text = "⬆",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Brush("#FFFFD65C"),
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            updateBadgeText = new TextBlock
            {
                Text = "新版本 · 点我更新",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("#FFF0F8FF"),
                VerticalAlignment = VerticalAlignment.Center
            };
            inner.Children.Add(updateBadgeText);
            updateBadge.Child = inner;
            updateBadge.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                e.Handled = true;
                OpenAvailableUpdatePrompt();
            };
            ToolTipService.SetInitialShowDelay(updateBadge, 200);
            petStage.Children.Add(updateBadge);
        }

        private void StartBackgroundUpdateChecks()
        {
            if (demo || smokeTest || previewPath != null) return;
            autoUpdateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
            autoUpdateTimer.Tick += delegate
            {
                autoUpdateTimer.Interval = TimeSpan.FromHours(6);
                CheckForProjectUpdates(true);
            };
            autoUpdateTimer.Start();
        }

        private void DisposeUpdateChecks()
        {
            if (autoUpdateTimer != null)
            {
                autoUpdateTimer.Stop();
                autoUpdateTimer = null;
            }
        }

        private void SyncUpdateBadgeVisibility()
        {
            if (updateBadge == null) return;
            bool bubbleShown = speechBubble != null && speechBubble.Visibility == Visibility.Visible && speechBubble.Opacity > 0.05;
            bool show = HasPendingUpdatePrompt && !IsDocked && !focus.IsActive && !drag.IsDragging && !bubbleShown;
            Visibility desired = show ? Visibility.Visible : Visibility.Collapsed;
            if (updateBadge.Visibility != desired)
                updateBadge.Visibility = desired;
        }

        private void SyncUpdateMenuLabels()
        {
            bool hasReady = availableUpdateReport != null && availableUpdateReport.CanAutoUpdate;
            if (contextCheckUpdateItem != null)
            {
                contextCheckUpdateItem.Header = hasReady ? "发现新版本 · 立即更新" : "检查更新";
                contextCheckUpdateItem.ToolTip = hasReady
                    ? availableUpdateReport.FormatSummary()
                    : "无需安装 Git，优先从 Gitee（国内直连）/ GitHub 检查并自动更新重启云宝";
            }
            if (trayCheckUpdateItem != null)
            {
                trayCheckUpdateItem.Text = hasReady ? "发现新版本 · 立即更新" : "检查更新";
            }
        }

        internal void ApplyAvailableUpdateReport(ProjectUpdateReport report, bool announce)
        {
            if (report != null && report.CanAutoUpdate)
            {
                bool isNewNotice = availableUpdateReport == null ||
                    !String.Equals(availableUpdateReport.UpdateKey, report.UpdateKey, StringComparison.Ordinal);
                availableUpdateReport = report;
                if (updateBadge != null)
                {
                    if (!String.IsNullOrEmpty(report.RemoteReleaseTag))
                        updateBadgeText.Text = "新版 " + report.RemoteReleaseTag + " · 点我更新";
                    else if (report.RemoteBehindCount > 0)
                        updateBadgeText.Text = "有新版本(" + report.RemoteBehindCount.ToString(CultureInfo.InvariantCulture) + ") · 点我更新";
                    else
                        updateBadgeText.Text = "有本地更新 · 点我更新";
                    updateBadge.ToolTip = report.FormatSummary() + "\n\n左键点击云宝或此提示即可自动更新";
                }
                SyncUpdateMenuLabels();
                SyncUpdateBadgeVisibility();
                if (announce && isNewNotice && !String.Equals(dismissedUpdateKey, report.UpdateKey, StringComparison.Ordinal))
                    TriggerCustomRainbowCue(RainbowCue.MidTaskCheckIn, "发现新版云宝啦！点我就能自动更新～", interactionClock.ElapsedMilliseconds);
            }
            else if (report != null && report.RemoteChecked && report.Status == ProjectUpdateStatus.UpToDate)
            {
                availableUpdateReport = null;
                SyncUpdateMenuLabels();
                SyncUpdateBadgeVisibility();
            }
        }

        private bool TryHandleUpdateClick()
        {
            if (!HasPendingUpdatePrompt) return false;
            OpenAvailableUpdatePrompt();
            return true;
        }

        private void OpenAvailableUpdatePrompt()
        {
            if (updateInstallInProgress) return;
            if (availableUpdateReport != null && availableUpdateReport.CanAutoUpdate)
                PresentUpdateReport(availableUpdateReport);
            else
                CheckForProjectUpdates(false);
        }

        private void CheckForProjectUpdates()
        {
            CheckForProjectUpdates(false);
        }

        private void CheckForProjectUpdates(bool silent)
        {
            if (demo || smokeTest || closing || updateCheckInProgress || updateInstallInProgress) return;
            if (!silent && availableUpdateReport != null && availableUpdateReport.CanAutoUpdate)
            {
                PresentUpdateReport(availableUpdateReport);
                return;
            }

            updateCheckInProgress = true;
            if (!silent)
            {
                long now = interactionClock.ElapsedMilliseconds;
                TriggerCustomRainbowCue(RainbowCue.MidTaskCheckIn, "我去帮你瞄一眼有没有新版本！", now);
            }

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
                    report = new ProjectUpdateReport { Status = ProjectUpdateStatus.NotAProjectDirectory, RemoteError = ex.Message };
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    updateCheckInProgress = false;
                    if (closing) return;
                    ApplyAvailableUpdateReport(report, silent);
                    if (!silent)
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
            if (report == null || (report.Status == ProjectUpdateStatus.NotAProjectDirectory && !report.RemoteChecked) ||
                (report.Status == ProjectUpdateStatus.RemoteDiverged && !report.HasLocalBuild))
            {
                ShowUpdateMessageBox(
                    report != null ? report.FormatSummary() : "暂无法检查更新，请稍后重试。",
                    "云宝 · 检查更新",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information,
                    MessageBoxResult.OK);
                return;
            }

            if (!report.CanAutoUpdate && String.IsNullOrEmpty(report.ProjectDirectory))
            {
                ShowUpdateMessageBox(
                    report.FormatSummary(),
                    "云宝 · 检查更新",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information,
                    MessageBoxResult.OK);
                return;
            }

            bool hasUpdate = report.CanAutoUpdate;
            string question = report.IsGiteeReleaseAttachment
                ? "\n\n是否立即从 Gitee 高速下载最新版并重启云宝？（无需安装 Git）"
                : report.ShouldDownloadArchive
                    ? "\n\n是否立即自动下载最新版并重启云宝？（无需安装 Git）"
                    : report.ShouldPullRemote
                        ? "\n\n是否立即自动更新、重新编译并重启云宝？"
                        : "\n\n是否重新编译本地源码并重启云宝？";
            MessageBoxResult defaultChoice = hasUpdate ? MessageBoxResult.Yes : MessageBoxResult.No;
            MessageBoxResult choice = ShowUpdateMessageBox(
                report.FormatSummary() + question,
                hasUpdate ? "云宝 · 发现新版本" : "云宝 · 检查更新",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information,
                defaultChoice);
            if (choice != MessageBoxResult.Yes)
            {
                if (hasUpdate && !String.IsNullOrEmpty(report.UpdateKey))
                {
                    dismissedUpdateKey = report.UpdateKey;
                    SyncUpdateBadgeVisibility();
                }
                return;
            }

            StartSelfUpdate(report);
        }

        private void SetUpdateProgressStatus(string text)
        {
            activeUpdateProgressText = text;
            SyncUpdateBadgeVisibility();
            UpdateStatusText(lastSnapshot);
        }

        private void StartSelfUpdate(ProjectUpdateReport report)
        {
            if (report == null || updateInstallInProgress) return;
            if (report.ShouldDownloadArchive)
            {
                StartArchiveSelfUpdate(report);
                return;
            }
            if (String.IsNullOrEmpty(report.ProjectDirectory)) return;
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

        private void StartArchiveSelfUpdate(ProjectUpdateReport report)
        {
            string installDir = report.InstallDirectory;
            string writeError;
            if (!ProjectUpdateChecker.CanWriteToDirectory(installDir, out writeError))
            {
                ShowUpdateMessageBox(writeError, "云宝 · 无法写入安装目录", MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK);
                return;
            }

            updateInstallInProgress = true;
            SetUpdateProgressStatus("正在下载新版…");
            TriggerCustomRainbowCue(RainbowCue.MidTaskCheckIn, "收到！我去下载新版，马上就回来～", interactionClock.ElapsedMilliseconds);

            ThreadPool.QueueUserWorkItem(delegate
            {
                string stagingRoot = null;
                string builtRoot = null;
                string stageError = "";
                bool ok = false;

                Action<string> progressCb = delegate(string progress)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (!closing && updateInstallInProgress)
                            SetUpdateProgressStatus(progress);
                    }));
                };

                // 1. If Gitee Release attachment ZIP is available, download straight from Gitee domestic CDN.
                if (report.IsGiteeReleaseAttachment)
                {
                    ok = ProjectUpdateChecker.StageArchiveUpdate(
                        report.RemoteArchiveUrl,
                        report.RemoteLatestCommit,
                        report.Branch,
                        report.RemoteReleaseTag,
                        progressCb,
                        out stagingRoot,
                        out builtRoot,
                        out stageError);
                }
                else
                {
                    // 2. If Gitee detected commits without a Release attachment yet, try Gitee domestic incremental first.
                    string incErr = "";
                    if (report.RemoteSource == "Gitee")
                    {
                        ok = ProjectUpdateChecker.TryStageGiteeIncrementalUpdate(report, progressCb, out stagingRoot, out builtRoot, out incErr);
                    }
                    // 3. Fallback to full archive download (GitHub main.zip).
                    if (!ok && !String.IsNullOrEmpty(report.RemoteArchiveUrl))
                    {
                        string zipErr;
                        ok = ProjectUpdateChecker.StageArchiveUpdate(
                            report.RemoteArchiveUrl,
                            report.RemoteLatestCommit,
                            report.Branch,
                            report.RemoteReleaseTag,
                            progressCb,
                            out stagingRoot,
                            out builtRoot,
                            out zipErr);
                        if (!ok)
                            stageError = !String.IsNullOrEmpty(incErr)
                                ? ("Gitee 增量：" + incErr + "\nGitHub 完整包：" + zipErr)
                                : zipErr;
                    }
                    else if (!ok)
                    {
                        stageError = incErr;
                    }
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (closing) return;
                    if (!ok)
                    {
                        updateInstallInProgress = false;
                        SetUpdateProgressStatus(null);
                        try { if (!String.IsNullOrEmpty(stagingRoot) && Directory.Exists(stagingRoot)) Directory.Delete(stagingRoot, true); } catch { }
                        App.Log("Archive self update", new InvalidOperationException(stageError));
                        if (!String.IsNullOrEmpty(report.RemoteWebUrl))
                        {
                            MessageBoxResult openPage = ShowUpdateMessageBox(
                                "自动下载新版未能完成，当前版本不受影响：\n\n" + stageError + "\n\n是否打开 Gitee 发行版页面手动查看或下载？",
                                "云宝 · 更新未完成",
                                MessageBoxButton.YesNo,
                                MessageBoxImage.Warning,
                                MessageBoxResult.Yes);
                            if (openPage == MessageBoxResult.Yes)
                            {
                                try { Process.Start(new ProcessStartInfo(report.RemoteWebUrl) { UseShellExecute = true }); } catch { }
                            }
                        }
                        else
                        {
                            ShowUpdateMessageBox(
                                "自动下载或编译新版未能完成，当前版本不受影响：\n\n" + stageError,
                                "云宝 · 更新失败",
                                MessageBoxButton.OK,
                                MessageBoxImage.Error,
                                MessageBoxResult.OK);
                        }
                        return;
                    }

                    try
                    {
                        SetUpdateProgressStatus("正在切换新版…");
                        bool syncSource = !String.IsNullOrEmpty(report.ProjectDirectory) &&
                            Directory.Exists(Path.Combine(installDir, "src")) &&
                            File.Exists(Path.Combine(installDir, "build.ps1")) &&
                            !Directory.Exists(Path.Combine(installDir, ".git")) &&
                            !File.Exists(Path.Combine(installDir, ".git"));
                        string stateJson = ProjectUpdateChecker.SerializeUpdateStateJson(
                            report.RemoteLatestCommit,
                            report.Branch,
                            report.RemoteLatestSubject,
                            report.RemoteLatestCommitUtc,
                            report.RemoteReleaseTag);
                        string logPath = Path.Combine(App.UserDirectory, "update.log");
                        string scriptPath = Path.Combine(Path.GetTempPath(), "RainbowDashSwap-" + Guid.NewGuid().ToString("N") + ".ps1");
                        int pid = Process.GetCurrentProcess().Id;
                        string script = ProjectUpdateChecker.BuildStagedSwapScript(pid, installDir, stagingRoot, builtRoot, syncSource, stateJson, logPath);
                        File.WriteAllText(scriptPath, script, new UTF8Encoding(true));

                        ProcessStartInfo psi = new ProcessStartInfo
                        {
                            FileName = "powershell.exe",
                            Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\"",
                            WorkingDirectory = installDir,
                            UseShellExecute = false,
                            CreateNoWindow = true
                        };
                        Process.Start(psi);
                        Application.Current.Shutdown();
                    }
                    catch (Exception ex)
                    {
                        updateInstallInProgress = false;
                        SetUpdateProgressStatus(null);
                        App.Log("Launch archive swap", ex);
                        ShowUpdateMessageBox(
                            "无法启动新版替换脚本：" + ex.Message,
                            "云宝 · 更新失败",
                            MessageBoxButton.OK,
                            MessageBoxImage.Error,
                            MessageBoxResult.OK);
                    }
                }));
            });
        }
    }
}
