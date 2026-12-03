---
codex: 1
project: Automata
code: AUT
layer: stories
status: living
updated: 2026-10-12
---
<!-- GENERATED from MindAttic.Tickets/data/Tickets.db by `tickets db render`. Do not edit: this file is rewritten from the database; change stories and tickets with the tickets CLI. -->

# Automata — User Stories
> ✅ done (shipped & tested) · 🟡 partial · ⬜ planned. Every ✅ cites the test.

## Priority backlog
_Nothing recorded yet._

## Tickets
> Permanent log of every change and fix — this repo's ticket system. Rows are append-only: never
> delete or reword one; only move its Status (open → closed / wont-do) and fill in Ref. Status is
> a word, not a glyph, so tickets don't count toward the story index. Keep this section last.

| ID | Date | Type | Status | Summary | Ref |
|---|---|---|---|---|---|
| AUT-T1 | 2026-10-12 | docs | closed | Start the permanent ticket log in USER_STORIES.md | — |
| AUT-T2 | 2026-10-13 | chore | closed | Move deploy script to repo-root deploy.ps1 (-Force/-Launch, rebuild only on change) and generate C:\Apps\Automata\deploy.bat in place of launch.bat | deploy.ps1 |
| AUT-T3 | 2026-10-13 | feature | wont-do | Move to MindAttic.Components.Wpf 5.0.0 and turn on McWindow.DarkTitleBar for its windows | portfolio reset: superseded, Automata is on MindAttic.Components.Wpf 19.0.0 (6321c50) |
| AUT-T4 | 2026-10-14 | chore | closed | NUnit tests for BrowserOperatorService (Automata.Core/Operator/BrowserOperatorService.cs): with scripted fake IToolCallingLlm providers and FakeBrowserSurface, cover picking the first provider whose IsConfiguredAsync is true, the no-provider Error event listing tried names, text-only turn ends the loop, ToolStarted/ToolCompleted events and ToolResults appended to history, unknown tool name and a tool that throws become IsError results instead of aborting, an LLM call that throws or returns null yields Error, and the maxIterations safety-cap Error; this is the AI repair loop and today is only touched incidentally by one ReplayEngine test | Automata.Tests/BrowserOperatorServiceTests.cs |
| AUT-T5 | 2026-10-14 | chore | closed | NUnit tests for the operator browser tools (Automata.Core/Operator/Tools: ClickButtonTool, SelectFormOptionTool, CheckCheckboxTool, SetFieldTool, TypeIntoFieldTool, UploadFileTool, GetPageStatusTool, LogNoteTool): drive InvokeAsync with JsonElement args against FakeBrowserSurface and cover empty or blank text_candidates returning an error JSON without touching the browser, candidates JSON-escaped into the eval script, ClickButton only settling when clicked is true, SelectFormOption native result vs widget result triggering ClickAtPointAsync at the reported center, not-found results, and upload/type paths issuing the right surface calls; only BrowserToolRegistry names are tested today | 0b08b86 |
| AUT-T6 | 2026-10-14 | chore | closed | NUnit tests for the Anthropic tool-calling path (Automata.Core/Operator/AnthropicToolClient.cs and AnthropicToolCallingLlm.cs): using a stub HttpMessageHandler, cover sk-ant-oat keys sent as Bearer vs plain keys as x-api-key plus anthropic-version header, tools omitted when empty, 429 and 529 retried honoring Retry-After then exponential backoff capped at MaxDelay, non-retryable status throwing HttpRequestException with status code, history mapping of UserText/AssistantTurn/ToolResults (tool_result with is_error) into messages, and content parsing of text and tool_use blocks into AssistantPart; only IsConfiguredAsync and key resolution are tested today | 3f85515 |
| AUT-T7 | 2026-10-14 | chore | closed | NUnit tests for the OpenAI and Gemini tool-calling providers (Automata.Core/Operator/OpenAiToolCallingLlm.cs, GeminiToolCallingLlm.cs): with a stub HttpMessageHandler cover request bodies (system prompt placement, tools/functionDeclarations omitted when empty, maxOutputTokens), history mapping including tool results tied to call ids (Gemini ToGeminiContents and WrapResponse of non-JSON content are internal and directly testable), response parsing of text and function/tool calls (FromGeminiParts, FromOpenAiMessage), missing-key InvalidOperationException, 429/5xx retry vs immediate throw, and a Gemini response with no candidates throwing; a mapping bug silently breaks AI step repair for that provider | GeminiToolCallingLlmTests.CreateTurnAsync_NoCandidates_ThrowsInvalidOperationException |
| AUT-T8 | 2026-10-14 | chore | closed | NUnit tests for ReplayRunState and BindingResolver as units (Automata.Core/Automation/Replay): ForkForRow copies outputs/variables/inputs/zoom but row writes do not leak back, row number published bare and qualified with a real # column winning, InnermostRow vs named Rows for TryRow, MergeFrom tallies plus zoom only, ClaimFirstWrite shared across forks and RestoreClaims, PushInputs/PopInputs never popping the run scope, OverlayRunInputs vs SetRunInputs, SplitOutputKey; and BindingResolver.Lookup found/absent/error per BindingKind, Prefix/Suffix, Url field routing, and each Missing message (in vs out of row scope); these are exercised only indirectly through engine tests | a53c471 |
| AUT-T9 | 2026-10-14 | chore | closed | NUnit tests for schedule entry validation now in Automata.App/AutomationController.cs ValidateScheduleEntry (plus ParseOverride and ToAutomataStep): extract to a Core class so it is testable, then cover missing name, missing task vs collection target, zero and too many triggers, bad or never-matching cron, interval under one minute, one-shot in the past refused only when the edit introduced it, AfterEntry missing/self/deleted target, cycle detection via TriggerEvaluator.WouldFormACycle, empty override collapsing to null, and unmapped RecordedStepKind throwing; the App project has no tests, so the rules that guard what reaches the scheduler are unverified | Automata.Tests/AutomationControllerRulesTests.cs |
| AUT-T10 | 2026-10-14 | chore | closed | NUnit tests for SchTasksRegistrar task XML (Automata.Runner/SchTasksRegistrar.cs, untested, Runner not referenced by Automata.Tests): make BuildTaskXml reachable (internal plus InternalsVisibleTo, or a static builder) and assert the XML parses, interval becomes PT{n}M repetition, both TimeTrigger and LogonTrigger present, InteractiveToken principal, battery settings false, IgnoreNew and PT72H limit, exe path and user XML-escaped (ampersand, angle brackets, quotes), and tick argument; a regression here silently stops the heartbeat on laptops or in session 0 | Automata.Tests/SchTasksRegistrarTests.cs |
| AUT-T11 | 2026-10-14 | chore | wont-do | NUnit tests for StoreUtil naming and cloning helpers (Automata.Core/Automation/Storage/StoreUtil.cs) directly: Slug lowercasing, collapsing punctuation runs, empty or all-symbol input becoming unnamed, 60-char cap; SafeFileName keeping case and extension, replacing invalid filename chars, 120-char cap; UniqueName case-insensitive with (2), (3) progression past taken suffixes; UtcNow truncated to whole milliseconds; Clone being a deep copy; RemapStepIds/RemapTaskIds leaving unmapped ids untouched with an empty map as no-op; currently only reached through CollectionStore and Archive duplicate tests | portfolio reset: audit-generated test nice-to-have, outside the Automata 3.0 milestone |
| AUT-T12 | 2026-10-15 | chore | closed | Remove duplicate command copies ( /quickload, /quicksave) now centralized at the user level (~/.claude/commands) | M.FLOW-T14 |
| AUT-T13 | 2026-10-16 | chore | closed | install.ps1 adds this repo's 9 .prose/commands stubs for the shared global commands, so any LLM client finds them | mindattic-agent-standard/install.ps1 run 2026-10-16 |
| AUT-T14 | 2026-10-16 | chore | closed | Bug hunt: run an exhaustive /bughunt over the whole repo and fix every real bug found (each fix under its own fix ticket), then hunt again; close this only when a full pass finds nothing | 56c2dfd9699033ac043f48ac0bc65a59abdeceed |
| AUT-T15 | 2026-10-16 | chore | wont-do | Run the full unit test suite and fix every failure (each under its own fix ticket) until it passes; put the passing run in --ref. No test project: close this wont-do saying so | portfolio reset: standing test sweep; tests run only on an explicit /test |
| AUT-T16 | 2026-10-16 | chore | wont-do | Clean up code and docs: remove dead code, stale comments and outdated or duplicated docs, and simplify where behaviour doesn't change (/simplify); tests stay green | portfolio reset: open-ended cleanup sweep |
| AUT-T17 | 2026-10-16 | docs | open | Bring docs/overview.md up to date for Automata 3.0 (what it is, setup, usage, runner commands, current state) and move NEXT_STEPS.md's phase log to docs/HISTORY.md, leaving its open items to docs/RELEASE.md | user request 2026-10-16: approved repo sweep |
| AUT-T18 | 2026-10-16 | docs | closed | Update USER_STORIES.md | — |
| AUT-T19 | 2026-10-18 | fix | closed | automata-runner dies with an unhandled SqliteException 'SQLite Error 10: disk I/O error' when the disk is full (Application log 2026-10-18 5:26 PM and 6:11 PM, with a crash popup each time): catch the failed database write, log it, back off and retry on the next tick instead of crashing the runner | Automata.Runner/Program.cs: wrap startup in try/catch, log to %TEMP%\automata-runner-error.log, exit RunnerExitCode.Fault instead of crashing; Automata.Tests all 755 green |
| AUT-T20 | 2026-10-18 | chore | open | Stop registering the MindAttic.Automata.Tick scheduled task (SchTasksRegistrar / IScheduledTaskRegistrar, App start-up); automata-runner keeps its 'tick' command for WatchDog to call (job now in MindAttic.WatchDog M.WD-T4) | scheduled-task consolidation 2026-10-18 |
| AUT-T21 | 2026-10-19 | chore | wont-do | Convert tracked source files to LF line endings via .gitattributes, per HOUSE-LAW-13 (low priority) | — |
| AUT-T22 | 2026-10-19 | fix | closed | Bump AutoWebNav/AutoWebNav.WebView2 4.0.0 -> 5.0.0 to pick up the off-screen-lane popup-window fix; rebuilt Automata.Runner Debug so the Automata.Tick scheduled task stops flashing small windows every 5 minutes | c86bac2 |
| AUT-T23 | 2026-10-20 | docs | closed | Publish Automata docs to GitHub Pages via the shared Agency DocFX pipeline: run adopt-docs-site.ps1 (README.md as home page, docs/*.md as articles, API reference only where the code builds in CI), enable Pages with build_type=workflow, set the repo homepage URL, retire tools/build-readme.ps1 and README.htm, confirm the docs Actions run is green and https://mindattic.github.io/Automata/ returns 200. Depends on MAT-T8. | — |
| AUT-T24 | 2026-10-20 | chore | closed | Move to MindAttic.Components.Wpf 19.0.0 (Mc->Ma rename): bump the PackageReference and confirm the build; a scan found no Mc-prefixed style/class usages of its own to rename | 6321c50 |
| AUT-T25 | 2026-10-22 | docs | closed | Update USER_STORIES.md | — |
| AUT-T26 | 2026-10-24 | docs | closed | Update USER_STORIES.md | — |
| AUT-T27 | 2026-10-31 | feature | closed | LAMP: move Automata's app-level settings and keys to MindAttic.Vault.Desktop (manifest, LoadOrSeed, shared named keys, cog opens Vault) | fab8d57 LampSettingsTests (31/31) |
| AUT-T28 | 2026-10-31 | docs | closed | Update USER_STORIES.md | — |
| AUT-T29 | 2026-11-02 | docs | closed | Adopt MindAttic.Agency docs-site pipeline, publish README to GitHub Pages (HOUSE-LAW-14) | — |
| AUT-T30 | 2026-11-02 | fix | closed | Bughunt sweep, two passes: find and fix real bugs across tracked source (user request 2026-11-02) | — |
| AUT-T31 | 2026-11-02 | fix | closed | Fix the open items the 2026-11-02 bughunt left for decision (masked-step LLM repair, end-of-run heal save, interval minimum, others) | — |
| AUT-T32 | 2026-11-10 | chore | closed | Crash recovery: commit the command-catalog sync (.agent/commands/*.md) and regenerated docs/USER_STORIES.md left uncommitted by the session crash | — |
| AUT-T33 | 2026-11-10 | chore | closed | Adopt the shared docs-site pipeline: turn on GitHub Pages | — |
| AUT-T34 | 2026-11-17 | docs | closed | Update USER_STORIES.md | — |
| AUT-T35 | 2026-11-21 | feature | wont-do | New Automata collection that drives Midjourney (upload female reference portrait + prompt, submit, wait, download candidates) looped over Unity.GridGame's 70-hero-class manifest | — |
| AUT-T36 | 2026-11-22 | docs | closed | 2026-11-22 morning | — |
| AUT-T37 | 2026-11-24 | fix | wont-do | Hunt the whole repo for real bugs with no time limit and fix every confirmed one | portfolio reset: open-ended bughunt; real bugs get their own fix tickets |
| AUT-T38 | 2026-11-24 | chore | closed | Automata moves to the MindAttic.Media.Capture.Wpf and .WebView2 packages | children done |
| AUT-T39 | 2026-11-24 | chore | closed | Automata.App references MindAttic.Media.Capture.Wpf 1.0.0 and MindAttic.Media.Capture.WebView2 1.0.0 instead of MindAttic.Capture.Wpf/.WebView2 1.0.0, with usings updated; builds | a2c16c3 |
| AUT-T40 | 2026-11-24 | docs | closed | App.xaml.cs capture comment (and any README/capture.json) names R:\MindAttic\Media\Capture\Automata | 80a1d6c6e4fe349e82ed533ec8b159acec31c844 |
| AUT-T41 | 2026-11-26 | fix | closed | Duplicating or importing a collection re-keys every task's step ids but leaves a binding that reads another task's step output (SourceTaskId + SourceStepId) pointing at the old step id, so it fails 'has not been produced yet' | 67326b7 |
| AUT-T42 | 2026-11-26 | fix | closed | A runTask step that opens the callee's start URL leaves the page at 100% zoom while the run still thinks it is zoomed | 3357e40 |
| AUT-T43 | 2026-11-26 | fix | closed | A run that throws (browser will not open, store fault) left its run record 'running' for ever and aborted the rest of the tick, losing the bookkeeping of entries that already ran | 1786a11 |
| AUT-T44 | 2026-11-26 | fix | closed | schedule add --after rejected the 8-character entry id that schedule list prints; it now accepts an unambiguous prefix | 94f6e26 |
| AUT-T45 | 2026-11-26 | fix | closed | Retry backoff delay overflowed int for a large multiplier or attempt count, making Task.Delay throw and fault the run | 45fdc15 |
| AUT-T46 | 2026-11-26 | fix | closed | RecorderFlowIO.Import throws on a non-object root or non-string field instead of returning a warning | 6cebeeba537de2b11f068bdb3527d5cddd9f4ee9 |
| AUT-T47 | 2026-11-26 | fix | closed | RunEngineAsync: a run-store failure in SaveOutputs/CompleteRun leaves runActive stuck true | 5673e738cef4d8babff1204ebc6a958a21dc9cb1 |
| AUT-T48 | 2026-11-26 | fix | closed | editor.js calls post('getDatasets') without importing post: ReferenceError rendering a step inside a loop whose dataset is not loaded | 6abda64 |
| AUT-T49 | 2026-11-26 | fix | closed | A failed draft leaves the Draft steps button stuck on 'Drafting…' and disabled | 56c2dfd9699033ac043f48ac0bc65a59abdeceed |
| AUT-T50 | 2026-11-26 | feature | closed | Automata: adopt (or confirm) the shared run menu over deploy-lib.ps1, run Redeploy, and confirm its exe lands and starts at R:\MindAttic\Apps\Automata\Debug and \Release; repoint anything in the repo still naming an old deploy path. Outcome: both builds exist under R: and launch | MAT-T360 done by 7177f42: Automata.App.exe and automata-runner.exe exist in R:\MindAttic\Apps\Automata\Debug and \Release |
| AUT-T51 | 2026-11-26 | chore | open | Delete the old C:\Apps\Automata deploy now that R:\MindAttic\Apps\Automata runs from both Debug and Release. Outcome: the folder is gone | — |
| AUT-T52 | 2026-11-27 | chore | closed | Portfolio reset (MAT-T324): release charter (docs/RELEASE.md, one milestone), bible, and triage of every open ticket into epic>feature>task for: Automata, Auto.GamePlay, Auto.WebNav, Auto.MidjourneyNav | 75947cf, b68116c, e0a3495, 2c20af8 |
| AUT-T53 | 2026-11-27 | feature | open | Automata 3.0 is complete as an engine: its demos pass, scheduling belongs to MindAttic.Scheduler, datasets can be managed and it runs from R: | — |
| AUT-T54 | 2026-11-27 | feature | open | Polish and release 3.0: the documentation describes Automata 3.0 as it ships and v3.0.0 is tagged | — |
| AUT-T55 | 2026-11-27 | feature | closed | Every bundled demo runs and passes its checks | children done |
| AUT-T56 | 2026-11-27 | feature | open | MindAttic.Scheduler owns the periodic tick; Automata stops registering its own Task Scheduler job | — |
| AUT-T57 | 2026-11-27 | feature | open | Datasets can be removed from the Data tab | — |
| AUT-T58 | 2026-11-27 | feature | open | The documentation describes Automata 3.0 and keeps the phase history apart from the current guide | — |
| AUT-T59 | 2026-11-27 | feature | open | v3.0.0 tagged once the milestone checks pass | — |
| AUT-T60 | 2026-11-27 | fix | closed | Fix the three tools/verify-demos.mjs failures recorded in NEXT_STEPS.md phase 36: the park example (now a 5-second wait) no longer parks, and the wolf-tshirts example is missing from the accounted-for list; verify-demos passes every check | b3b2ddb |
| AUT-T61 | 2026-11-27 | feature | open | Data tab: a per-dataset delete (confirm modal, like every other delete) that hides the dataset per HOUSE-LAW-2 (rows kept, name free for reuse only via the existing restore rules); NUnit coverage in DatasetStore tests | — |
| AUT-T62 | 2026-11-27 | chore | open | After the milestone checks pass, tag v3.0.0 on main and push the tag; note the tag in docs/RELEASE.md section 6 | — |
| AUT-T63 | 2026-11-29 | feature | closed | Replace the README-rendered GitHub Page with a marketing brochure (.github/brochure.json, shared Agency generator, MAT-T356) | 1488a86 |
| AUT-T64 | 2026-11-29 | chore | closed | README.md becomes the standard short pointer to the repo's MindAttic docs wiki page; its full content moves to docs/overview.md, the wiki front page (MAT-T355) | — |
| AUT-T65 | 2026-11-30 | feature | closed | Record a browser task in the live WebView2 pane, edit it as a typed step tree, or author it in plain language | built: NEXT_STEPS.md v3 phases 1-36 |
| AUT-T66 | 2026-11-30 | feature | closed | Record what the person does into steps | built: NEXT_STEPS.md phases 18, 32, 34 |
| AUT-T67 | 2026-11-30 | feature | closed | As the owner, I want to record a task by doing it once in the live pane, so that I never write automation code; recording, harvesting and uploading reach behind shadow roots and same-origin frames | built: NEXT_STEPS.md phases 18, 34 |
| AUT-T68 | 2026-11-30 | feature | closed | As the owner, I want to import and export Chrome Recorder flows and the Automata zip and json formats, so that a task travels between machines and tools | built: NEXT_STEPS.md: the two formats a task can leave in; RecorderFlowIO (d114b22) |
| AUT-T69 | 2026-11-30 | feature | closed | Edit a task as a nested, typed step tree | built: NEXT_STEPS.md phases 2, 13, 19-26 |
| AUT-T70 | 2026-11-30 | feature | closed | As the owner, I want to refine a recorded task as a nested step tree with one wrench per row, branches, loops and called tasks, so that a recording becomes a reliable task | built: NEXT_STEPS.md phases 13, 19, 20, 21, 26 |
| AUT-T71 | 2026-11-30 | feature | closed | As the owner, I want a WCAG 2.2 AA sidebar with a light theme, wrapping rows and a detachable panel, so that the editor stays usable at any size | built: NEXT_STEPS.md phases 1, 24, 25 |
| AUT-T72 | 2026-11-30 | feature | closed | Author or rescue steps in plain language; the LLM is opt-in | built: NEXT_STEPS.md phases 6, 27 |
| AUT-T73 | 2026-11-30 | feature | closed | As the owner, I want to write a task as Gherkin or have the LLM draft steps, so that I can start a task without recording it | built: NEXT_STEPS.md phase 6; FlowAuthoringService |
| AUT-T74 | 2026-11-30 | feature | closed | As the owner, I want an opt-in LLM to repair one step that fails to resolve, with masked steps never sent, so that a run survives a redesign without me | built: NEXT_STEPS.md phase 27; AUT-T31 (12f53f3) |
| AUT-T75 | 2026-11-30 | feature | closed | Replay a task faithfully with self-healing element resolution and real control flow | built: NEXT_STEPS.md phases 4, 5, 14-16, 30, 33, 35 |
| AUT-T76 | 2026-11-30 | feature | closed | Find the element again after a site redesign | built: NEXT_STEPS.md phases 30, 35 |
| AUT-T77 | 2026-11-30 | feature | closed | As the owner, I want every element remembered eight ways and re-learned on a fallback match, so that a task keeps working when the markup changes | built: NEXT_STEPS.md phases 30, 35; FingerprintResolver |
| AUT-T78 | 2026-11-30 | feature | closed | Walk the step tree with bindings, outputs and control flow | built: NEXT_STEPS.md phases 4, 5, 14-16, 33 |
| AUT-T79 | 2026-11-30 | feature | closed | As the owner, I want steps to bind values, emit outputs and take parameters, so that one task serves many inputs | built: NEXT_STEPS.md phases 4, 5, 15, 16 |
| AUT-T80 | 2026-11-30 | feature | closed | As the owner, I want waits that really wait and zoom as a step, so that slow or dense pages replay reliably | built: NEXT_STEPS.md phases 14, 33 |
| AUT-T81 | 2026-11-30 | feature | closed | Datasets, harvesting and one SQLite store | built: NEXT_STEPS.md phases 9, 11, 17, 22, 36 |
| AUT-T82 | 2026-11-30 | feature | closed | Harvest a page into a dataset and loop over it | built: NEXT_STEPS.md phases 9, 11, 22 |
| AUT-T83 | 2026-11-30 | feature | closed | As the owner, I want to harvest a list on a page into a dataset, nested fields as columns, and loop a task over it, so that one recording handles many rows | built: NEXT_STEPS.md phases 9, 11, 22 |
| AUT-T84 | 2026-11-30 | feature | closed | Everything lives in one SQLite database; files only travel | built: NEXT_STEPS.md phase 36 |
| AUT-T85 | 2026-11-30 | feature | closed | As the owner, I want collections, datasets, schedules, runs and settings in one SQLite database with a one-time legacy import, so that nothing is lost between versions | built: NEXT_STEPS.md phase 36; AUT-LAW-1 |
| AUT-T86 | 2026-11-30 | feature | closed | As the owner, I want Automata's provider, theme and LLM keys to live in MindAttic Vault, so that they are set once for every app | built: fab8d57 (AUT-T27) |
| AUT-T87 | 2026-11-30 | feature | closed | The headless runner, scheduling, park and resume | built: NEXT_STEPS.md phases 7, 7b, 8, 8b-8e, 31 |
| AUT-T88 | 2026-11-30 | feature | closed | automata-runner runs tasks in off-screen lanes, one task at a time | built: NEXT_STEPS.md phases 7, 31 |
| AUT-T89 | 2026-11-30 | feature | closed | As the owner, I want automata-runner to run a task in an off-screen lane from the command line, so that tasks run without the window | built: NEXT_STEPS.md phases 7, 31 |
| AUT-T90 | 2026-11-30 | feature | closed | As the owner, I want a Runs tab with each run's events and outputs, so that I can see what happened while I was away | built: NEXT_STEPS.md phase 7b |
| AUT-T91 | 2026-11-30 | feature | closed | Schedules with several triggers, chains, park and resume | built: NEXT_STEPS.md phases 8, 8b-8e |
| AUT-T92 | 2026-11-30 | feature | closed | As the owner, I want to schedule a task with several triggers and chains from the Schedule tab, so that chores run on their own | built: NEXT_STEPS.md phases 8, 8b, 8e |
| AUT-T93 | 2026-11-30 | feature | closed | As the owner, I want a long wait to park, release its lane and resume on a later tick, with a live lane strip, so that waits cost nothing | built: NEXT_STEPS.md phases 8c, 8d |
| AUT-T94 | 2026-11-30 | feature | closed | Built and deployed by the shared run menu | built: 7177f42 |
| AUT-T95 | 2026-11-30 | feature | open | Automata runs only from R:\MindAttic\Apps; the old C:\Apps\Automata copy is gone | — |
| AUT-T96 | 2026-12-03 | chore | closed | Commit the regenerated docs/USER_STORIES.md before the workspace reset (MAT-T541) | f45b4b3 |
| AUT-T97 | 2026-12-03 | chore | open | Where a non-epic ticket filed without a parent is seated and flagged, so none enters the plan unseated; move its children to where they really belong | — |
| AUT-T98 | 2026-12-03 | chore | closed | Where a non-epic ticket filed without a parent is seated and flagged, so none enters the plan unseated; move its children to where they really belong | children done |
