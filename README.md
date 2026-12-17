# 云宝桌宠 · Rainbow Dash Desktop

一款会陪你工作的 Windows 动画桌宠。你给 Codex 派任务，云宝就抬蹄回应。任务进行时，她坐在云上翻书。完工后，你还可以和她碰蹄。闲下来时，她会在桌面散步、飞一圈，困了就趴到云上小睡。碧琪偶尔也会推着派对大炮来串门。

[开始使用](#构建与运行) · [动作动图](#动作更新回顾) · [使用说明](docs/使用说明.md) · [完整更新记录](CHANGELOG.md)

## 动作更新回顾

### 2026-12-17 · 八帧慢走、自由巡游与开机自启

![云宝的八帧慢走循环](https://raw.githubusercontent.com/Atlantisking23/rainbow-dash-desktop/5fbf7b5608281e75785c7d4d654e58a992aa77e6/docs/walk-preview.gif)

- 云宝会在当前屏幕工作区散步和飞行。地面有弧线、S 型、斜走和中途停下「东张西望」四种路线。空中有高弧线、波浪俯冲和折返绕飞，彩虹尾迹跟随飞行方向翻转。
- 站立、读书、睡觉和互动时，云宝会朝向屏幕内侧。她在左半屏朝右，在右半屏朝左。点击头、翅膀或书本的判定也随姿态镜像。
- 自动入睡后，云宝会在 5–10 分钟内醒来继续巡游。手动选择 **让云宝休息睡觉** 可以让她睡到被唤醒。鼠标路过是否打断或唤醒、自动小睡是否醒来，都可在 **休息与睡眠** 调整。
- 27 张收边素材换上了更粗的深天蓝外轮廓。桌宠大小和 Windows 缩放均为 100% 时，侧边为 114 × 136 像素，悬停探出为 126 × 136，上沿为 114 × 114，下沿为 118 × 102。
- 窗口化游戏等场景中，即使系统暂时丢失鼠标捕获，只要继续按住左键，云宝就会跟随光标。透明区域继续点穿，刷新置顶时保留当前窗口的焦点。

**行为与陪伴 → 待机时自由走动与飞行** 默认开启。**行走范围** 和 **飞行范围** 各有四档，可独立选择。默认是 **大范围巡游** 和 **大幅飞跃**，空闲时切换档位即可预览。

要在登录 Windows 后自动启动云宝，开启 **窗口与显示 → 开机自动启动**，也可以使用托盘的同名开关。移动程序后，从新位置打开云宝并重新开启一次，即可更新启动路径。

### 2026-12-11 · 多屏拖动、检查更新、额度与动画回退

云宝跨不同缩放比例的屏幕拖动时会跟随鼠标方向，重启后也会恢复已保存的副屏位置。五小时和一周额度分别更新，接口暂缺其中一项时会保留那一项仍有效的读数。任务 PNG 损坏时会尝试播放同一状态的 GIF，串门循环缺少中间帧时会用同一序列的相邻帧继续播放。

### 2026-12-10 · 多屏与跨电脑运行

桌宠会按当前屏幕的缩放和工作区重新计算收边位置。动画校准配置损坏时，程序会用默认设置启动。通过 ZIP 下载后，可双击 `build.bat` 编译。

### 2026-12-10 · 修复云宝本体消失

只剩阴影、状态文字和额度圈时，新版会尝试用仍可读取的姿态画出云宝。找不到可用动画时，桌宠窗口会提示「未找到动画资源」。

### 2026-12-05 · 五位小伙伴来串门

![串门动画预览。苹果嘉儿抛来苹果酒，碧琪推来派对大炮，柔柔飞来加油，紫悦递书，珍奇送来星光墨镜。](https://raw.githubusercontent.com/Atlantisking23/rainbow-dash-desktop/f9acd7f4607c249c769e0036d8e79f71791700a9/docs/mane5-visit-highlights.gif)

每位小伙伴都有自己的入场、道具和对话，云宝也会换一套专属动作来回应。

| 来访的小伙伴 | 桌面上会发生什么 |
| --- | --- |
| **苹果嘉儿** | 她顺手抛来一杯苹果酒。云宝双蹄接住，仰头喝出一圈泡沫胡子。 |
| **碧琪** | 派对大炮把云宝吓得一跳。回过神来，她笑得捂住肚子，又跃起跟碧琪碰蹄。 |
| **柔柔** | 第一声「Yay！」轻得要云宝凑近听。柔柔鼓起勇气再喊一次，云宝也展翅欢呼。 |
| **紫悦** | 她用魔法递来《无畏天马》新卷。云宝抢着抱住书，还假装淡定，把书藏在翅膀后偷看。 |
| **珍奇** | 云宝先护住刘海，发现来的是一副星光墨镜，立刻扶着镜框展翅耍帅。 |

云宝空闲时，右键选择 **和云宝互动 → 邀请小伙伴来串门**，再指定角色或随机邀请。自动串门默认开启，可在 **行为与陪伴 → 小伙伴串门频率** 调整。开启 **减少动效** 时会暂停串门动画。收到新任务、开始拖动或进入专注模式时，云宝会结束当前串门。

### 2026-12-02 · 碰蹄、苹果酒、敬礼和待机小动作

从 **和云宝互动** 可以找云宝碰蹄、递一杯苹果酒，或夸她「酷上 20%」。碰蹄时她会伸出前蹄迎上来，听到夸赞会回一个闪电飞马队敬礼。当天的更新也修复了手动专注退出和任务中互动的衔接。

![碰蹄、喝苹果酒和夸赞敬礼的三组动作](https://raw.githubusercontent.com/Atlantisking23/rainbow-dash-desktop/f9acd7f4607c249c769e0036d8e79f71791700a9/docs/menu-interactions-preview.gif)

清醒时，云宝会展翅、刨蹄、悬停踢云、偷看小说和摆耳摇尾。困了会打哈欠，睡着还会在云上翻身。右键选择 **和云宝互动 → 云宝的小动作** 可预览小动作。

![展翅、刨蹄、悬停踢云、偷看小说、摆耳摇尾、打哈欠和云上翻身的动作预览](https://raw.githubusercontent.com/Atlantisking23/rainbow-dash-desktop/f9acd7f4607c249c769e0036d8e79f71791700a9/docs/idle-actions-preview.gif)

### 2026-12-01 · DeepSeek Harness 任务同步

DeepSeek Harness 加入后，云宝能跟随本机 Codex、Gemini（Antigravity）和 DeepSeek Harness 的任务状态。三个来源的完工庆祝、受挫安抚和长任务探班都可触发，任务数按来源统计。

### 2026-11-29 · 完工庆祝、顺毛爱心和陪伴战报

完工后 6 秒内点云宝可以碰蹄，轻轻在她头部来回移动鼠标可以顺毛，触发爱心和表情回应。右键可以开启 15、25 或 45 分钟的番茄钟，陪伴战报里可查看任务、互动记录和勋章。

![给云宝顺毛时的表情与爱心粒子](https://raw.githubusercontent.com/Atlantisking23/rainbow-dash-desktop/f9acd7f4607c249c769e0036d8e79f71791700a9/docs/companionship-preview.gif)

### 2026-11-28 · 部位互动、彩虹音爆和小龟坦克

清醒站立时，连点头部会甩刘海，点翅膀会整理羽毛，点尾巴或可爱标志会摆出得意的姿势。读书时连点书本，云宝也会抬头看你。

![点击头部、翅膀和尾部时触发的甩刘海、整理羽毛和得意动作](https://raw.githubusercontent.com/Atlantisking23/rainbow-dash-desktop/f9acd7f4607c249c769e0036d8e79f71791700a9/docs/touch-reactions-preview.gif)

快速拖动云宝会拉出六色尾迹，持续高速拖动可触发侧视彩虹音爆。也可以右键选择 **和云宝互动 → 测试彩虹音爆特效**。

![云宝飞过侧视彩虹音爆的特效预览](https://raw.githubusercontent.com/Atlantisking23/rainbow-dash-desktop/f9acd7f4607c249c769e0036d8e79f71791700a9/docs/rainboom-preview.gif)

云宝睡满 15 分钟后，小龟坦克会戴着护目镜出现。在 **休息与睡眠 → 看看睡觉彩蛋（坦克）** 可以直接预览。

![戴着护目镜的小龟坦克飞到熟睡的云宝身边](https://raw.githubusercontent.com/Atlantisking23/rainbow-dash-desktop/f9acd7f4607c249c769e0036d8e79f71791700a9/docs/tank-preview.gif)

### 2026-11-11 · 拖动冲刺

按住云宝左右拖动，她会顺着拖动方向冲刺。拖动时维持原本的角色比例，松手后恢复当前任务动作。

![向左和向右拖动时的冲刺姿势对照](https://raw.githubusercontent.com/Atlantisking23/rainbow-dash-desktop/f9acd7f4607c249c769e0036d8e79f71791700a9/docs/sprint-directions-preview.gif)

### 2026-11-09 · 收边探头

把云宝拖到屏幕边缘松手，她会缩进去露个脑袋，额度环也会藏起来。悬停会多探出一点，点一下或往里拖可展开。这次更新对齐了左右收边、展开的姿势和位置。

![左右两侧、上沿和下沿的探头表情演示](https://raw.githubusercontent.com/Atlantisking23/rainbow-dash-desktop/f9acd7f4607c249c769e0036d8e79f71791700a9/docs/docking-preview.gif)

### 2026-11-03 · 清醒待机、云上睡眠和醒来

10 月 28 日加入清醒站立和云上睡眠，11 月 3 日改善了状态切换。云宝平时站在桌面上等任务，长时间空闲后才趴到云上睡觉。新任务或主动互动会让她醒来，起身后接回当前任务的动作。

![清醒站立、趴下入睡、云上小憩和醒来](https://raw.githubusercontent.com/Atlantisking23/rainbow-dash-desktop/f9acd7f4607c249c769e0036d8e79f71791700a9/docs/rest-preview.gif)

### 2026-10-24 至 10-26 · 接单、翻页和额度环

接到任务会抬蹄，处理时安静读书并翻页，结束时合书庆祝。中断也有独立动作。两个小圆环显示 Codex 五小时和一周的剩余额度，悬停可查看详情，双击可请求刷新。

![接单、翻页、合书、庆祝、休息和冲刺的基础动作演示](https://raw.githubusercontent.com/Atlantisking23/rainbow-dash-desktop/f9acd7f4607c249c769e0036d8e79f71791700a9/docs/animation-preview.gif)

## 构建与运行

需要 Windows 10 或 11、.NET Framework 4.7.2 或更高版本，以及 C# 编译器和 WPF 组件。下载或克隆仓库后，在仓库根目录双击 `build.bat`，也可在 PowerShell 中执行以下命令。

```powershell
.\build.bat
.\RainbowDash.exe
```

如果要直接运行 `build.ps1`，可以为本次 PowerShell 进程指定执行策略。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\RainbowDash.exe
```

构建后的 `RainbowDash.exe` 会从同目录的 `assets/` 加载动画。想先看任务和休息动作，可以在退出正在运行的云宝后使用 `.\RainbowDash.exe --demo`。展开、收边和隐藏可用 `Ctrl + Alt + F10` 切换，也可以从系统托盘找回云宝。

换电脑时，请把 `RainbowDash.exe`、`RainbowDash.exe.config` 和 `assets/` 一起复制，并把它们放在同一目录。要从桌面启动，可以创建一个指向 `RainbowDash.exe` 的快捷方式。

### 检查更新

从源码目录启动云宝后，在右键或托盘菜单选择 **检查更新**。Git 克隆和 `git worktree` 都能检查远程更新，当前分支需关联上游。可快进的更新会列出提交摘要，确认后先拉取，再运行 `build.ps1` 并重启。分支已分叉时，请在 Git 中处理后再检查远程更新。ZIP 下载版只检查本地改动，包括 `RainbowDash.manifest`。仅有本地改动时，可直接重新编译。失败详情见 `%LOCALAPPDATA%\RainbowDashDesktop\update.log`。

## 常用操作

| 操作 | 效果 |
| --- | --- |
| **和云宝互动 → 预览专属动画** | 试看任务和休息动画。「和云宝互动」下也有碰蹄、递苹果酒和夸赞。 |
| **休息与睡眠 → 让云宝休息睡觉** | 马上让云宝趴在云上小憩。「看看睡觉彩蛋（坦克）」也在这里。 |
| **和云宝互动 → 查看今日陪伴与战报** | 查看任务、互动和勋章。系统托盘也有入口。 |
| **窗口与显示 → 减少动效** | 主要任务状态改用静态姿势，暂停自动巡游和随机小动作。 |
| **额度 → 查看额度详情** | 查看剩余比例、重置时间和最后同步时间。云宝收边时可从托盘查看。 |

## 任务和额度同步

- **Codex。** 云宝读取本机 Codex 会话事件，跟随任务进度切换动作。
- **Gemini（Antigravity）。** 在本机 Antigravity 的主会话里发送任务，云宝会从收到任务切换到读书，再按结果播放完成或中断动作。桌宠检测本机进程，并以只读方式读取 `%USERPROFILE%\.gemini\antigravity\brain` 下的 `transcript.jsonl`。子代理会话会被过滤。
- **DeepSeek Harness。** 桌宠从 `%USERPROFILE%\.dsh\sessions` 只读获取主会话的开始、审批等待、完成和中断事件。设置 `DSH_HOME` 后改用该目录下的 `sessions`。会话的 Zstandard 帧由程序增量解码。

三种来源都可触发完工庆祝、连续受挫时的安抚和长任务探班。三种来源各完成至少一次任务，可解锁「三擎全能王」。陪伴战报和偏好设置保存在本机的 `%LOCALAPPDATA%\RainbowDashDesktop`。

实时额度刷新需要登录本机的官方 Codex CLI。缺少官方 Codex 时，额度详情会提示原因。五小时和一周额度分别更新，接口只返回其中一项或暂时查询失败时，云宝会沿用各项仍有效的记录。缺少有效读数的一圈显示「未知」。登录自启、边缘停靠和额度故障处理见 [使用说明](docs/使用说明.md)。

## 开发与素材

`src/` 包含 C# 源码，`assets/` 包含动画帧、配置和制作记录，`tests/` 包含回归检查，`docs/` 包含使用说明和预览。在仓库根目录运行 `.\tests\run-tests.ps1`，各版验证结果见 [验证记录](docs/验证记录.md)。

本项目为非官方同人桌宠。Rainbow Dash（云宝）及《My Little Pony》的相关权利归 Hasbro 及相应权利人。动画制作过程与参考来源见 [CREDITS](CREDITS.md)。
