# Agent

为本机的 Agent（AI 编程工具）安装钩子后，DeckIsland 可以：

- 在收起的刘海或胶囊上显示各会话的状态：运行中、待审批、待回答、已完成。
- 一轮对话完成时发送一条通知；需要审批或提问时发送一条留在岛上的通知。
- 直接在岛上或通知页中允许、拒绝操作，或回答工具的提问（可以选择选项，也可以输入自己的回答）。

全部在本机处理：钩子通过本机命名管道把会话状态交给 DeckIsland，不经过网络。Claude Code、CodeAgent、Qoder 的钩子会给出会话记录文件的位置，DeckIsland 只在本机读取其中新增的内容，用来得知你在工具中拒绝了操作或中断了本轮对话。

## 开启工具

1. 打开 设置 › 通知 › Agent。
2. 点“查找已安装的工具”。DeckIsland 按各工具的设置目录和程序位置查找，并在“本机的工具”中列出找到的工具。
3. 打开工具一行右侧的开关，或用“全部开启”“全部关闭”一次处理所有找到的工具。开启时 DeckIsland 在该工具的设置文件中加入钩子，关闭时删除。
4. 有的工具开启后还需要在工具中完成一两步，状态一栏显示“还需完成一步”或“还需完成两步”，单击可以查看步骤。工具的第一个会话到达后，状态变为“已连接”。

表格的“审批”“提问”两列写明岛上能做什么：“可在岛上审批”（“可在岛上回答”）表示岛上和工具内都可以处理，先作出的决定生效；“仅提醒”表示岛上只提醒，需要回到工具内处理；“不提醒”表示该工具不报告这一事件。可以改为“仅在岛上审批”或“仅在岛上回答”的项目，见下文“审批与提问”。

几个应用共用同一个设置文件时算作一个工具。例如 Claude Code CLI、Claude 桌面版和 IDE 扩展都读取 `%USERPROFILE%\.claude\settings.json`，安装一次即可。

安装会修改该工具的用户设置文件：

- 只添加 DeckIsland 自己的条目，命令为 DeckIsland 目录中的 `brim.exe hook ...`（目录中缺少 `brim.exe` 时设置页会说明，此时无法安装钩子，请重新安装 DeckIsland）。文件中原有的设置和其他钩子保持不变。
- 首次修改前，在同一目录保留一份 `<文件名>.deckisland-backup` 副本。
- 卸载只删除 DeckIsland 添加的条目。
- 文件不是有效的 JSON 时不作修改，并在设置页说明。
- DeckIsland 移动到其他目录后，该工具的状态显示“需要更新”，选择“更新 Hooks”即可。

## 支持的工具

| 工具 | 设置文件 | 岛上能做的事 |
|---|---|---|
| Claude Code（CLI、桌面版、IDE 扩展） | `%USERPROFILE%\.claude\settings.json`（或 `CLAUDE_CONFIG_DIR`） | 显示状态、完成通知、审批（允许、拒绝，以及 Claude Code 提供的总是允许等选项）、回答提问 |
| Codex（CLI、桌面版） | `%USERPROFILE%\.codex\hooks.json`（或 `CODEX_HOME`） | 显示状态、完成通知、审批（允许、拒绝；需打开开关）；计划模式的提问只提醒 |
| Antigravity（桌面版、IDE、CLI） | `%USERPROFILE%\.gemini\config\hooks.json` | 显示状态、完成通知；提问只提醒 |
| Cursor（编辑器、CLI） | `%USERPROFILE%\.cursor\hooks.json` | 显示状态、完成通知 |
| CodeAgent CLI | `%USERPROFILE%\.cac\settings.json`（或 `CODEAGENT3_CONFIG_DIR`） | 显示状态、完成通知、审批、回答提问（需打开开关） |
| Qoder（CLI、桌面版、IDE） | `%USERPROFILE%\.qoder\settings.json`（或 `QODER_CONFIG_DIR`） | 显示状态、完成通知、审批（IDE 需打开开关）、回答提问（桌面版需打开开关；IDE 只提醒） |
| Qoder CN（CLI、桌面版、IDE） | `%USERPROFILE%\.qoder-cn\settings.json`（或 `QODERCN_CONFIG_DIR`） | 同 Qoder |
| WorkBuddy | `%USERPROFILE%\.workbuddy\settings.json` | 显示状态、完成通知、审批（允许、拒绝；需打开开关） |
| WorkBuddy AI | `%USERPROFILE%\.workbuddy-ai\settings.json` | 显示状态、完成通知、审批（允许、拒绝；需打开开关）；提问只提醒 |
| ZCode（自带的 Agent） | `%USERPROFILE%\.zcode\cli\config.json` | 显示状态、完成通知、审批、回答提问（需打开开关） |
| OpenCode（CLI、桌面版） | 插件 `%USERPROFILE%\.config\opencode\plugins\deckisland.js` | 显示状态、完成通知、审批（允许一次、总是允许、拒绝）；1.x 可回答提问，2.x 的提问只提醒 |
| MiMo Code（CLI） | 插件 `%USERPROFILE%\.config\mimocode\plugins\deckisland.js` | 显示状态、完成通知、审批、回答提问 |
| Command Code（CLI、桌面版） | 模组 `%USERPROFILE%\.commandcode\mods\deckisland.ts` | 显示状态、完成通知、审批（允许、拒绝）、回答提问（均需打开开关） |
| Kimi Code（桌面版、CLI） | `%USERPROFILE%\.kimi-code\config.toml`（或 `KIMI_CODE_HOME`） | 显示状态、完成通知；等待审批或回答时只提醒 |
| TRAE（含 TRAE SOLO） | `%USERPROFILE%\.trae\hooks.json` | 显示状态、完成通知；等待审批或回答时只提醒 |
| TRAE CN（含 TRAE SOLO CN） | `%USERPROFILE%\.trae-cn\hooks.json` | 显示状态、完成通知；等待审批或回答时只提醒 |

“需打开开关”的含义见下文“审批与提问”。

说明：

- **Claude Code** 的提问和审批一样通过审批钩子发出：Claude Code 自己的提示照常显示，岛上也可以回答，先作出的回答生效。
- **Codex** 只运行你审阅过的钩子。安装后在 Codex 中输入 `/hooks`（桌面版在 设置 › Hooks）信任 DeckIsland 的钩子，它们才会运行；钩子有变动（例如“更新 Hooks”之后）需要再次审阅。Codex 提示中的“允许类似命令”无法由钩子选择：打开“仅在岛上审批”后，在岛上选择“在 Codex 中处理”，再在 Codex 中选择。
- **Antigravity** 的桌面版、IDE 和 CLI 读取同一个钩子文件，算作一个工具。它的钩子没有审批事件，审批仍在 Antigravity 中处理；提问时岛上只提醒，在 Antigravity 中回答后提醒自动关闭。
- **Cursor** 的钩子没有审批事件，审批仍在 Cursor 中处理。Cursor 默认也会运行 Claude Code 设置文件中的钩子；DeckIsland 只根据 Cursor 自己的钩子显示 Cursor 的会话，因此要看到它的会话，请安装 Cursor 一行的钩子。
- **CodeAgent、Qoder、Qoder CN** 使用 Claude Code 的钩子格式。**Qoder IDE 与 Qoder CN IDE** 要等钩子返回后才显示自己的审批卡片或提问，所以它们的审批默认只提醒（打开“仅在岛上审批”后在岛上处理），提问只提醒。IDE 每轮结束后就结束会话，岛上把该会话保留为空闲。
- **WorkBuddy 与 WorkBuddy AI** 的钩子无法添加“总是允许”规则，也无法回答提问，所以岛上只提供“允许”和“拒绝”，提问仍在应用中回答。默认情况下两者执行命令时不会请求审批，此时岛上也不显示审批。
- **OpenCode** 没有命令钩子。DeckIsland 把插件 `deckisland.js` 写入它的插件目录，OpenCode 启动时加载；卸载时删除该文件。安装后需重启 OpenCode。OpenCode 自己的提示和岛上的按钮同时可用，先作出的回答生效。同一个文件适用于 OpenCode 2.x 和 1.18.29 起的 1.x，但 2.x 的插件无法回答提问，岛上只提醒。
- **MiMo Code** 基于 OpenCode 1.x，使用同一个插件。小米 MiMo 桌面版不加载用户插件，所以只显示 MiMo Code CLI 的会话。
- **Command Code** 的命令钩子没有审批事件，因此 DeckIsland 写入模组 `deckisland.ts`，CLI 和桌面版在新会话中加载；卸载时删除该文件。默认岛上只提醒审批和提问；打开“仅在岛上…”后先在岛上等待。Command Code 出于安全强制要求的确认，始终在 Command Code 中完成。
- **Kimi Code** 的钩子是 `config.toml` 末尾的 `[[hooks]]` 表，安装后需重启 Kimi Code。它的钩子不能做决定：岛上显示一条一直保留的提醒，在 Kimi Code 中回答后关闭。
- **TRAE 与 TRAE CN** 各有自己的 `hooks.json`，需分别安装。安装后在 TRAE 的 设置 › Hooks 中开启已配置的全局钩子，并把钩子命令的运行方式从沙盒改为本地运行：在沙盒中钩子不会运行，也没有任何提示。钩子无法回答 TRAE 自己的提示，所以岛上只提醒。在 TRAE 中中断一轮对话时不会运行任何钩子：该会话仍显示为运行中，30 分钟没有消息后移除。
- **ZCode** 设置文件中的钩子默认关闭。安装时会打开该文件 `hooks` 中的 `enabled`；卸载时，只有其中没有其他钩子了才会关回去。你在 ZCode 中可选的内置 Agent（如 Claude Code、Codex）使用各自的设置，不受影响。
- Antigravity 和 Kimi Code 把钩子当作命令行来运行。DeckIsland 目录的路径含空格时，写入的是其短路径，这些工具可以正常运行。Codex 通过 PowerShell 运行钩子，含空格的路径写成 `& 'C:\Program Files\DeckIsland\brim.exe' hook codex`。

DeepSeek Harness（没有命令钩子）和 QwenWork（它的钩子无法回答审批）暂不支持，“查找已安装的工具”也不会列出它们。

## 审批与提问

工具需要审批或提问时，岛上会出现一条留住的通知，收起行上该会话显示为等待。在哪里回答，取决于钩子等待期间工具是否显示自己的提示。

### 工具和岛上都可以回答

包括 Claude Code、CodeAgent、Qoder 与 Qoder CN 的桌面版和 CLI、ZCode、OpenCode、MiMo Code 的审批，以及 Claude Code、Qoder 与 Qoder CN 的 CLI、MiMo Code 的提问。工具自己的提示照常显示，岛上也可以回答，先作出的回答生效：

1. 悬停或点击岛打开通知页。审批会显示要运行的命令或要修改的文件，以及“允许”“拒绝”。工具提供其他允许方式时，岛上为每种方式显示一个按钮并标明范围（如“总是允许……（此项目）”），只应用你选择的那一种。提问会列出每个问题及其选项，并提供输入自己回答的输入框。
2. 在岛上作出回答后，工具立即继续。
3. 先在工具中回答，岛上的通知会自动关闭。多数工具在操作执行、你发送新提示或本轮结束时关闭；在 Claude Code、CodeAgent、Qoder 中拒绝或中断时，DeckIsland 通过会话记录得知，并在几秒内关闭通知。

### 岛上等待时工具不显示提示

包括 Codex、WorkBuddy、WorkBuddy AI、Qoder 系列 IDE 的审批，Command Code 的审批和提问，以及 CodeAgent、Qoder 系列桌面版、ZCode 的提问。这些工具要等钩子返回后才显示自己的提示。

- 默认岛上只提醒，没有按钮；工具照常显示自己的提示，在工具中回答后提醒关闭。
- 在 设置 › 通知 › Agent 的表格中，把该工具的“审批”或“提问”从“仅提醒”改为“仅在岛上…”后，你在岛上回答，工具此时不显示自己的提示。出现以下情况时，工具会照常自己询问：通知离开了岛（闪动通知的时间到了，或留住的通知超过最长停留时间；想留出回答的时间，请把该时刻设为常驻）、该时刻在提示样式中设为“不提示”、你关闭通知或选择“在 <工具> 中处理”“在 <工具> 中回答”，或者 DeckIsland 没有运行。

### 只提醒

Kimi Code、TRAE、TRAE CN 的审批和提问，以及 Antigravity、OpenCode 2.x、Codex（计划模式）、Qoder 系列 IDE、WorkBuddy AI 的提问无法由钩子决定：岛上显示一条留住的提醒，在工具中回答后关闭。

## 提示样式

设置 › 通知 › Agent 中的“提示样式”决定每个时刻在岛上如何显示。一个样式包含四个时刻：新指令（“开始处理指令”，带指令内容；会话的第一条指令标题为“会话开始”）、本轮完成、工具需要审批、工具提问。每个时刻可以选择：

- 不提示：岛上不显示，通知仍进入通知页。
- 仅显示文字：岛上显示图标和文字几秒，没有效果和提示音。
- 通用 · 闪动或通用 · 常驻：按 设置 › 通知 › 通用 中的“闪动”或“常驻”设置显示。
- 自定义 · 闪动或自定义 · 常驻：使用自己的时间、效果、辉光颜色和提示音。

“默认”样式中，新指令只显示文字；本轮完成、审批和提问以“辉光 + 液态”效果闪动，并配有自己的提示音，以便与应用的通知区分：本轮完成为绿色辉光，审批为琥珀色辉光，提问为蓝色辉光。每个工具使用一个样式，刚开启的工具使用“默认”。要让某个工具与众不同，选择“新建样式”，再在“使用此样式的工具”旁点“添加工具”；删除样式后，使用它的工具回到“默认”。每个时刻右侧的播放按钮会发送一条示例通知。页面右上角的“恢复默认”会还原“默认”样式、删除你创建的样式，并把所有“仅在岛上…”项改回“仅提醒”；已开启的工具保持开启。

## 收起行

刘海和胶囊的“通知”部分默认也会显示 Agent 的会话：每个活动会话一个圆形图标（工具自己的图标；桌面版未安装时为首字母），最多共 5 个，最需要你处理的会话在最右。图标的环显示该会话的状态：运行时为蓝色；等待审批或回答时为黄色并轻微抖动；完成后为绿色并带对勾。后面的文字说明唯一运行中的会话已运行多久，或有几个在运行、在等待。点击会打开通知页。可在 设置 › 收起外观 › 显示内容 中关闭或移动“通知”；“显示 Agent 会话”和“合并为一组”的开关在 设置 › 通知 › 通用。已完成的会话显示 10 分钟；运行中的会话 30 分钟没有任何消息则视为已结束。

## 连接其他工具

未列出的工具也可以连接。在设置页的“其他工具”中点“查看连接方法”，选择下面两种方式之一：输入工具名称后，窗口会给出可直接复制的设置或命令，并在工具的第一个会话到达时显示“已连接”。

### 钩子与 Claude Code 相同的工具

如果工具的钩子从标准输入接收含 `hook_event_name` 和 `session_id` 的 JSON，并使用 Claude Code 的事件名（`SessionStart`、`UserPromptSubmit`、`PostToolUse`、`Stop`、`PermissionRequest`、`PreToolUse` 等），把下面这条作为它的钩子命令：

```
"C:\Program Files\DeckIsland\brim.exe" hook claude --name "工具名称"
```

`--name` 是 DeckIsland 显示的名称；`--id` 设置自己的标识，不填时由名称生成。审批（`PermissionRequest`）和提问（`PreToolUse` 中的 `AskUserQuestion`）要等待回答，请给这些钩子设置 30 分钟以上的超时；其他事件可以在后台运行。工具是否接受钩子返回的内容，取决于工具本身。

### 其他工具：用脚本报告状态

在工具的钩子、插件或你自己的脚本中运行：

```
brim agent report --tool "工具名称" --session 会话ID --state working --project 项目
```

`--state` 可取 `started`、`working`、`approval`（等待审批）、`question`（等待回答）、`done`（本轮完成）、`idle`（空闲，等待下一条指令）、`ended`（会话结束，从收起行消失）。可选：`--title` 当前任务，`--message` 最后一条回复。

要在岛上审批，发送一条带按钮并等待结果的通知，再按它打印的键继续：

```
brim notify send "要运行一条命令吗" -b "npm test" -s "工具名称" --action allow=允许 --action deny=拒绝 --timeout 5m
```

退出码为 0 时，标准输出是所选按钮的键；为 4（被关闭）或 5（超时）时，回到工具自己的流程。完整选项见 `brim --help` 和[通知](notices.md#brim-命令)。
