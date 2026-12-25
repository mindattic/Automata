---
layer: port
status: living
ticket: AUT-T111
---
# Electron port: callers, windows and ids

The caller inventory that section 6 of the Electron standard
(`mindattic-agent-standard/docs/ELECTRON-STANDARD.md`) asks for. Taken on 2026-12-25 at Automata `4863446`.
Line numbers in `src/` are that commit's; other work was in progress in `src/` at the time.

Searched: the repos under `D:\Projects\MindAttic`, the shortcuts in `R:\Apps`, the Start menu and the desktop,
the registered scheduled tasks, Auto.GamePlay's TourGroup and MindAttic.Scheduler's `jobs.json`.
`GunGreenEyes` was not searched.

The WPF exe is `Automata.App.exe` (`Automata.App/Automata.App.csproj`). The Electron exe is
`Automata.Electron.exe`, with `resources\backend\Automata.UiHost.exe` as its backend.

Each entry is **kept** (the UiHost, Core or the kit keeps it), **repointed** (a ticket changes the caller) or
**shimmed**. **Nothing is shimmed:** no old binary names the exe.

## 1. Programs and files that name the exe

| Caller | Where | What it does | Mark |
|---|---|---|---|
| This repo's run menu | `run.ps1:49`, `:51`, `:55` | `Exe`, the publish project and the `--write-settings-manifest` PostBuild | Repointed: AUT-T140 |
| Auto.GamePlay TourGroup | `Auto.GamePlay/tours/mindattic.tourgroup.json:401` | entry `Automata` starts `Automata.App.exe` | Repointed: AUTO-T148 (already filed) |
| `R:\Apps\MindAttic Apps\Automata.lnk` | built by `mindattic-agent-standard/shared/refresh-shortcuts.ps1` | opens `R:\Apps\Automata\Automata.App.exe` | Repointed: it follows `run.ps1`'s `Exe` (AUT-T140) |
| Repo tools | `tools/collect-names.mjs:70`, `tools/verify-js.mjs:228`, `tools/verify-ui.mjs:545`, `:556` | build and start `Automata.App` | Repointed: AUT-T141 (`verify-ui.mjs` is not ported) |
| verify-automata-ui skill | `.claude/skills/verify-automata-ui/SKILL.md:3`, `:8`, `:21` | describes and starts the WPF app | Repointed: AUT-T141 |
| Tests that read the WPF sources | `Automata.Tests/LampSettingsTests.cs:490`, `Automata.Tests/LiveWaitTests.cs:311` | read `Automata.App/wwwroot` | Repointed: AUT-T144, which deletes those files |
| Docs | `docs/BIBLE.md:29`, `docs/RELEASE.md:18`, `:29`, `.github/brochure.json:40` | name the WPF project or exe | Repointed: AUT-T140 and AUT-T144 |

No new ticket was filed in another repo: the one outside caller of the app already has AUTO-T148.

`automata-runner.exe` (`Automata.Runner`) is a separate console program and is not part of the port. These call
it, not the app, and are **kept**: MindAttic.Scheduler's job `Automata.Tick`
(`MindAttic.Scheduler/jobs.json:5`, `:9`; test `MindAttic.Scheduler/tests/install.Tests.ps1:30`), the registered
task `\MindAttic\Scheduler\Automata.Tick`, `docs/SPEC.md:43`, and `tools/verify-demos.mjs:24`,
`verify-live.mjs:26`, `verify-shop.mjs:23`. AUT-T140 ships it beside the Electron app.

## 2. Switches

| Switch | Where | Caller | Mark |
|---|---|---|---|
| `--write-settings-manifest` | `Automata.App/App.xaml.cs:77` | `run.ps1:55` | Kept: `src/Automata.UiHost/Program.cs:7`; the caller moves in AUT-T140 |
| `-capture video`, `-capture screen N` (Debug builds only) | `Automata.App/App.xaml.cs:92` | no program found that passes it to Automata | **Unsure:** neither the UiHost nor the Electron app has MindAttic.Media.Capture, and no ticket read for this inventory covers it |

The same development-only capture feature also has `capture.json` rules (`Automata.App/capture.json`, raised from
`AutomationController.MomentReached`, `Automata.App/MainWindow.xaml.cs:98`) and the panel's
`window.mindattic.capture` (`MainWindow.xaml.cs:439`). All are **unsure** for the same reason.

## 3. Pipes, mutexes, protocol, app bus

- **Named pipes:** none in this repo's code.
- **Mutexes:** none. The WPF app is not single-instance; the Electron app will be, through the kit (AUT-T139).
- **`x://` protocol:** none registered. `https://automata.local/` is a WebView2 virtual host inside the app
  (`MainWindow.xaml.cs:445`, `:470`); the renderer becomes `app://automata/`. The tools that look for it move in
  AUT-T141.
- **App-bus source names:** none.

## 4. Other names something outside the process relies on

| Name | Where | Mark |
|---|---|---|
| Live Observation instance `Automata`, panes `panel` and `target` (`awn-observe`) | `MainWindow.xaml.cs:31` | Kept: `src/Automata.UiHost/TargetPage.cs:159`-`161` |
| Window title from Live Observation (`Automata - PID: n` form) | `MainWindow.xaml.cs:41` | **Unsure:** the Electron title is `Automata`; no caller found that reads the PID from the title |
| Session recording `Automata-session-<time>` in Downloads | `MainWindow.xaml.cs:36` | Kept: `src/Automata.UiHost/TargetSessionRecording.cs:42`-`43` |
| MindAttic.Log application `Automata` | `Automata.Core/Extensions/ServiceCollectionExtensions.cs:37` | Kept: Core |
| Vault settings app id `Automata` | `Automata.Core/Automation/Storage/AutomataVaultSettings.cs:24` | Kept: Core |
| `%TEMP%\automata-error.log` | `App.xaml.cs:37` | Kept as errors to the log: AUT-T139 |
| `AUTOMATA_SETTINGS_PATH` | `Automata.Core/Automation/Data/AutomataDatabase.cs:42` | Kept: Core, AUT-T139 |
| `AUTOMATA_PANEL_PROFILE_DIR`, `AUTOMATA_TARGET_PROFILE_DIR` | `MainWindow.xaml.cs:429`, `:480` | Kept: AUT-T139. Site logins start fresh in the new partition |
| `AUTOMATA_PANEL_CDP_PORT`, `AUTOMATA_TARGET_CDP_PORT` (preferred ports 9370, 9371) | `MainWindow.xaml.cs:413`-`414`, `:434`, `:485` | Kept: AUT-T139. The target one is already read by `src/Automata.Electron/src/main/debugPort.ts:28`; both panes share one port |
| `AUTOMATA_FILE_DIALOG_PATH` | `Automata.Core/Automation/AutomationController.cs:1011` | Kept: Core |
| Store overrides `AUTOMATA_DB_PATH`, `_LOGS_ROOT`, `_DEMOS_ROOT`, `_COLLECTIONS_ROOT`, `_DATASETS_ROOT`, `_RUNS_ROOT`, `_SCHEDULE_PATH`, `_PARKED_ROOT` | `Automata.Core` | Kept: Core |

## 5. Windows and views

| Window | XAML lines | Size | Mark |
|---|---|---|---|
| `MainWindow` (`Automata.App/MainWindow.xaml`), title `Automata` | 47 | 1400 x 1000, opens at 0,0; **no minimum in the XAML** | AUT-T125 |
| `DetachedPanelWindow` (`Automata.App/DetachedPanelWindow.cs`), title `Automata — Build` | 0 (code only, 40 lines) | 460 x 900 by default (`MainWindow.xaml.cs:294`-`295`), minimum 340 x 400 | AUT-T138 |
| `App.xaml` (theme only, not a view) | 11 | - | goes with AUT-T144 |

For `createApp({ window })`: `width: 1400, height: 1000`. The WPF window sets no `minWidth` or `minHeight`, so
any minimum the Electron app uses is a new choice. The sidebar column is 420 wide by default, 340 to 720, with a
6 px splitter; its width and the detached window's bounds are saved in the app's settings.

The other dialogs are not WPF windows: an error message box (`App.xaml.cs:41`), the file pickers
(`Automata.App/WpfFilePicker.cs`), and the panel's `#settings-modal`, `#demos-modal` and `#modal`. The panel is
`wwwroot/panel.html` with 24 JS files.

## 6. `x:Name` and `AutomationId`

`MainWindow.xaml` has `RootGrid` (line 9), `SidebarColumn` (14), `ControlPanel` (22), `SidebarSplitter` (26,
accessible name `Sidebar width`, line 31), `TargetAddressBar` (43) and `TargetBrowser` (44). No tour names any
of them, and no test finds an element by them. They are WPF internals and are not kept as DOM ids;
`Sidebar width` stays the splitter's accessible name (AUT-T125). `tools/verify-ui.mjs:717`-`754` reads
`MainWindow.xaml.cs` as text, and is not ported.

## 7. DOM ids a tour, test or doc names

The panel's element ids are what tours, tools and docs use. All stay as DOM ids (**kept**).

### TourGroup stops (`Auto.GamePlay/tours/mindattic.tourgroup.json`)

| Id | Tour lines | `panel.html` |
|---|---|---|
| `btn-settings` | 404 | 22 |
| `set-regen-demos` | 405 | 103 |
| `demos-take-tour` | 406 | 144 |
| `modal-ok` | 407, 408, 410, 412, 414 | 167 |
| `tab-runs` | 416 | 42 |
| `tab-build` | 417 | 39 |

### Static ids in `panel.html`, named by tools or docs

Lines are in `tools/verify-ui.mjs` unless another file is named; the first few uses.

| Id | `panel.html` | Named at |
|---|---|---|
| `btn-help` | 14 | 1477, 1487, 2822 |
| `btn-stop` | 19 | 1111, 1132 |
| `btn-continue` | 20 | 1154, 1159 |
| `btn-cancel-run` | 21 | 1155, 1172, 1190 |
| `btn-settings` | 22 | 1296, 1342, 2248 |
| `sr-status` | 33 | 915; `NEXT_STEPS.md:84` |
| `tab-build` | 39 | 493, 878 |
| `tab-schedule` | 40 | 1494, 2407 |
| `tab-data` | 41 | 2296 |
| `tab-runs` | 42 | 2655, 2703 |
| `view-build` | 45 | 1501 |
| `tree` | 56 | 430, 439, 441 |
| `editor` | 59 | 1672, 1680 |
| `advanced` | 61 | 2326 |
| `btn-draft` | 67 | 507, 2327 |
| `view-schedule` | 74 | 495, 1502 |
| `view-data` | 79 | 495 |
| `view-runs` | 84 | 495 |
| `settings-modal` | 89 | 1289, 1348 |
| `settings-modal-close` | 93 | 1347, 2762 |
| `open-vault` | 98 | 1343 |
| `set-regen-demos` | 103 | 2249, 2281 |
| `btn-import` | 108 | 2769 |
| `btn-export` | 109 | 2757 |
| `set-detach` | 126 | 1297, 1302 |
| `demos-modal` | 133 | 2271 |
| `demos-modal-close` | 137 | 2270 |
| `demos-body` | 139 | 2250, 2282 |
| `demos-regen` | 142 | 2289 |
| `log` | 155 | 914, 1187; `NEXT_STEPS.md:84`, `:1208` |
| `modal` | 159 | 421, 482 |
| `modal-title` | 161 | 411, 1469 |
| `modal-msg` | 162 | 2154 |
| `modal-list` | 163 | 459, 462 |
| `modal-form` | 164 | 1364, 2416 |
| `modal-ok` | 167 | 416, 1850 |
| `modal-cancel` | 168 | 2159, 2476 |

The other `panel.html` ids are named by no tour, test or doc found: `url`, `go`, `btn-record`, `rec-preview`,
`rec-preview-title`, `rec-steps`, `tree-section`, `tree-title`, `btn-new-collection`, `allow-repair`, `task`,
`run`, `cancel`, `settings-title`, `btn-import-workspace`, `btn-export-workspace`, `btn-folder`, `lbl-layout`,
`demos-title`, `log-title`, `modal-input`.

### Ids the JS creates, named by `tools/verify-ui.mjs`

| Id | Created in (`wwwroot/`) | Id | Created in (`wwwroot/`) |
|---|---|---|---|
| `ed-settings` | `editor.js:147` | `ed-action` | `editor.js:151` |
| `ed-output` | `editor.js:166` | `ed-value` | `editor.js:40` |
| `ed-pause` | `editor.js:174` | `ed-wait-mode` | `editor.js:205` |
| `ed-wait-ms` | `editor.js:236` | `ed-wait-timeout` | `editor.js:226` |
| `ed-wait-poll` | `editor.js:231` | `ed-cond-op` | `flow-fields.js:60` |
| `ed-write-append` | `flow-fields.js:174` | `ed-write-reset` | `flow-fields.js:179` |
| `ed-write-reset-row` | `flow-fields.js:179` | `ed-zoom` | `flow-fields.js:230` |
| `ed-agg-op` | `flow-fields.js:212` | `ed-agg-column` | `flow-fields.js:215` |
| `ed-harvest-pick-row` | `flow-fields.js:277` | `ed-harvest-add-field` | `flow-fields.js:305` |
| `ti-add` | `task-inputs.js:45` | `to-add` | `task-inputs.js:57` |
| `dataset-list` | `data.js:25` | `feature-text` | `flow.js:107` |
| `draft-feature` | `flow.js:71` | `draft-insert` | `flow.js:75` |
| `btn-new-schedule` | `schedule.js:288` | `schedule-list` | `schedule.js:307` |
| `sched-cron-note-<n>` | `schedule.js:529` | `run-list` | `runs.js:76` |
| `btn-refresh-runs` | `runs.js:63` | `ma-tooltip` | `tooltip.js:20` |

`ma-tooltip` is the panel's own tooltip element; the kit's tooltip may replace it (**unsure**).
`verify-ui.mjs` also checks that `#btn-run`, `#llm-claude`, `#key-openai`, `#set-radius`, `#set-theme` and
`#set-engine-defaults` do **not** exist (lines 939, 1345). The ids in `tools/verify-js.mjs` belong to its own
fixture pages, not to Automata.
