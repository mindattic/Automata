import { defineContract, t } from "@mindattic/electron-bridge/contract";

// Every call, state path and event the sidebar uses, served by Automata.UiHost over Automata.Core's AutomationController
// and AiRunService. "(was x)" names the WPF panel's message or window.ssPanel handler it replaces.
//
// The renderer keeps what only the screen knows: the selection, expanded rows, the open tab, dialogs, which step asked
// for a harvest pick, and the target page's address bar (the kit's EmbeddedBrowser, locked by automata.run's
// lockReason). It also shows the file dialogs, and sends the host the paths chosen.
//
// A command answers when it is accepted, not when a run or draft ends. What it changed arrives as state; a refusal or a
// failure is a line in the log, as in the WPF panel, except where a result carries an `error` to show in place.
//
// No state, event or result carries a secret. API keys stay in MindAttic Vault: only anyKeyConfigured crosses. What a
// masked step types is held back too: see TaskStep.withheld and TaskInputField.withheld.

/** Importing or exporting a whole workspace, or rewriting the examples, can outlast the default timeout. */
const FILE_TIMEOUT_MS = 120_000;

/** The answer of a method that has nothing to return. */
const Done = t.object({}).named("Done");

const NoParams = t.object({}).named("NoParams");
const CollectionRef = t.object({ collectionId: t.string() }).named("CollectionRef");
const TaskRef = t.object({ taskId: t.string() }).named("TaskRef");

const utc = (what: string) => t.string().describe(`${what} ISO 8601 UTC.`);

// ---- the model: Automata.Core/Automation/Model, with the same JSON names; a field Core leaves out is left out here ----

const RetryPolicy = t
  .object({ maxAttempts: t.integer(), delayMs: t.integer(), backoffMultiplier: t.number() })
  .named("RetryPolicyInfo");

const EngineSettings = t
  .object({
    defaultStepTimeoutMs: t.optional(t.integer()),
    selfHeal: t.optional(t.boolean()),
    allowLlmRepair: t.optional(t.boolean()),
    retry: t.optional(RetryPolicy),
    continueOnStepError: t.optional(t.boolean()),
    continueOnTaskError: t.optional(t.boolean()),
    browserProfile: t.optional(t.string()),
    screenshotOnFailure: t.optional(t.boolean()),
    llmProvider: t.optional(t.string()),
  })
  .named("EngineSettings")
  .describe("What one scope overrides; a field left out is inherited, and an empty object overrides nothing.");

const EngineFloor = t
  .object({
    defaultStepTimeoutMs: t.integer(),
    selfHeal: t.boolean(),
    allowLlmRepair: t.boolean(),
    retry: RetryPolicy,
    continueOnStepError: t.boolean(),
    continueOnTaskError: t.boolean(),
    browserProfile: t.string(),
    screenshotOnFailure: t.boolean(),
    llmProvider: t.string(),
  })
  .named("EngineFloor")
  .describe("The built-in value of every engine setting, under all scopes.");

const Binding = t
  .object({
    kind: t
      .enum(["literal", "stepOutput", "taskInput", "datasetColumn", "datasetRow", "envVar"])
      .named("BindingSource"),
    literal: t.optional(t.string()),
    prefix: t.optional(t.string()),
    suffix: t.optional(t.string()),
    sourceTaskId: t.optional(t.string()),
    sourceStepId: t.optional(t.string()),
    outputField: t.optional(t.string()),
    parameterName: t.optional(t.string()),
    datasetName: t.optional(t.string()),
    columnName: t.optional(t.string()),
    envVarName: t.optional(t.string()).describe("The variable's name; its value never leaves the host."),
    label: t.optional(t.string()),
  })
  .named("Binding");

const Condition = t
  .object({
    left: Binding,
    op: t
      .enum([
        "equals",
        "notEquals",
        "contains",
        "notEmpty",
        "empty",
        "exists",
        "notExists",
        "greaterThan",
        "lessThan",
        "isTrue",
        "isFalse",
      ])
      .named("ConditionOperator"),
    right: t.optional(Binding),
  })
  .named("Condition");

const Target = t
  .object({
    id: t.optional(t.string()),
    cssSelector: t.optional(t.string()),
    xPath: t.optional(t.string()),
    tag: t.string(),
    classList: t.array(t.string()),
    nameAttr: t.optional(t.string()),
    typeAttr: t.optional(t.string()),
    visibleText: t.optional(t.string()),
    ariaRole: t.optional(t.string()),
    ariaLabel: t.optional(t.string()),
    nearbyLabelText: t.optional(t.string()),
    placeholder: t.optional(t.string()),
  })
  .named("TargetElement")
  .describe("AutoWebNav's ElementFingerprint.");

const Wait = t
  .object({
    mode: t.enum(["duration", "untilTimeOfDay", "untilCondition", "untilSignal"]).named("WaitKind"),
    durationMs: t.optional(t.integer()),
    timeOfDay: t.optional(t.string()).describe("HH:mm:ss."),
    timeZoneId: t.optional(t.string()),
    condition: t.optional(Condition),
    pollMs: t.integer(),
    signalName: t.optional(t.string()),
    timeoutMs: t.optional(t.integer()),
    parkAfterMs: t.integer(),
  })
  .named("Wait");

const ForEach = t
  .object({
    source: Binding,
    inlineValues: t.optional(t.array(t.string())),
    rowVariableName: t.string(),
  })
  .named("ForEachLoop");

const DatasetWrite = t
  .object({
    datasetName: t.string(),
    format: t.string().describe("csv or json."),
    columns: t.record(Binding),
    append: t.boolean(),
    resetOnFirstWrite: t.boolean(),
  })
  .named("DatasetWrite");

const Harvest = t
  .object({
    itemSelector: t.string(),
    expectedCount: t.optional(t.integer()),
    fields: t.array(
      t
        .object({
          name: t.string(),
          selector: t.optional(t.string()),
          source: t.enum(["text", "attribute", "href"]).named("HarvestFieldSource"),
          attributeName: t.optional(t.string()),
        })
        .named("HarvestColumn"),
    ),
    datasetName: t.string(),
    format: t.string().describe("csv or json."),
    append: t.boolean(),
    dedupeBy: t.optional(t.string()),
    maxRows: t.optional(t.integer()),
  })
  .named("Harvest");

const Aggregate = t
  .object({
    datasetName: t.string(),
    columnName: t.string(),
    op: t.enum(["sum", "count", "min", "max", "average"]).named("AggregateFunction"),
  })
  .named("Aggregate");

const Step = t
  .object({
    id: t.string(),
    parentStepId: t
      .optional(t.string())
      .describe("The step this one is a substep of; left out at the top level. Stands in for Core's nested children."),
    action: t
      .enum([
        "navigate",
        "click",
        "typeText",
        "setValue",
        "pressEnter",
        "check",
        "uncheck",
        "selectRadio",
        "selectOption",
        "uploadFile",
        "waitForElement",
        "assertElement",
        "extractText",
        "group",
        "wait",
        "forEach",
        "if",
        "else",
        "runTask",
        "writeDataset",
        "extractAll",
        "setZoom",
        "aggregate",
        "checkElement",
      ])
      .named("StepKind"),
    label: t.string(),
    target: t.optional(Target),
    value: t.optional(t.string()),
    url: t.optional(t.string()),
    pauseForUser: t.boolean(),
    isCommitPoint: t.boolean(),
    timeoutMs: t.optional(t.integer()),
    outputs: t.optional(
      t.array(
        t.object({ name: t.string(), type: t.string(), description: t.optional(t.string()) }).named("StepOutputField"),
      ),
    ),
    bindings: t.optional(t.record(Binding)),
    masked: t.boolean().describe("What the step types is a password or other secret."),
    withheld: t
      .optional(t.array(t.string()))
      .describe(
        "The fields of a masked step that are set but not sent: value, url, forEach.inlineValues, or a binding's typed text as <binding>.literal, .prefix or .suffix, where <binding> is bindings.<field>, runTaskInputs.<name>, writeDataset.columns.<name>, condition.left, condition.right, wait.condition.left, wait.condition.right or forEach.source. In automata.task.save, a field still listed keeps what the host has stored; one not listed becomes what was sent. A listed field on a step that is no longer masked is cleared, so unmasking never shows it.",
      ),
    wait: t.optional(Wait),
    forEach: t.optional(ForEach),
    condition: t.optional(Condition),
    pairedIfId: t.optional(t.string()),
    runTaskId: t.optional(t.string()),
    runTaskInputs: t.optional(t.record(Binding)),
    runTaskOpensStartUrl: t.boolean(),
    writeDataset: t.optional(DatasetWrite),
    harvest: t.optional(Harvest),
    aggregate: t.optional(Aggregate),
    zoomPercent: t.optional(t.integer()),
    settings: t.optional(EngineSettings),
  })
  .named("TaskStep");

const Steps = t.array(Step).describe("Every step at every depth, each before its substeps, siblings in run order.");

const Task = t
  .object({
    schemaVersion: t.integer(),
    id: t.string(),
    collectionId: t.string(),
    name: t.string(),
    description: t.string(),
    startUrl: t.optional(t.string()),
    inputs: t.array(
      t
        .object({
          name: t.string(),
          description: t.optional(t.string()),
          default: t.optional(t.string()),
          withheld: t
            .optional(t.array(t.string()))
            .describe(
              "['default'] when a masked step takes its value from this input and its default is set but not sent. In automata.task.save, listed keeps the default the host has stored, also under a new name when it is the only withheld input renamed; not listed, it becomes what was sent. Listed on an input that no masked step takes its value from any more, it is cleared, so unmasking never shows it.",
            ),
          from: t.optional(
            t
              .object({ taskId: t.string(), taskName: t.optional(t.string()), outputName: t.string() })
              .named("TaskOutputSource"),
          ),
        })
        .named("TaskInputField"),
    ),
    outputs: t.array(
      t
        .object({
          name: t.string(),
          description: t.optional(t.string()),
          sourceStepId: t.string(),
          sourceOutputField: t.optional(t.string()),
        })
        .named("TaskOutputField"),
    ),
    steps: Steps,
    createdUtc: utc("When it was made."),
    modifiedUtc: utc("When it was last saved."),
    settings: t.optional(EngineSettings),
    demo: t
      .optional(t.object({ key: t.string(), factoryHash: t.string() }).named("TaskDemoOrigin"))
      .describe("Set on a generated example; sent back unchanged."),
  })
  .named("AutomationTask");

const Collection = t
  .object({
    id: t.string(),
    name: t.string(),
    description: t.string(),
    settings: t.optional(EngineSettings),
    tasks: t.array(Task).describe("In run order."),
  })
  .named("TaskCollection");

// ---- schedule ----

const TargetKind = t.enum(["collection", "task"]).named("ScheduleTarget");

const Trigger = t
  .object({
    id: t.string(),
    kind: t.enum(["manual", "cron", "interval", "oneShot", "afterEntry"]).named("ScheduleTriggerKind"),
    enabled: t.boolean(),
    cronExpression: t.optional(t.string()),
    timeZoneId: t.optional(t.string()),
    intervalSeconds: t.optional(t.integer()),
    anchorUtc: t.optional(utc("Where an interval counts from.")),
    fireAtUtc: t.optional(utc("When a one-off fires.")),
    afterEntryId: t.optional(t.string()),
    requiredOutcome: t.enum(["succeeded", "failed", "completed"]).named("ScheduleRequiredOutcome"),
    catchUp: t.enum(["skip", "runOnceImmediately"]).named("ScheduleCatchUp"),
  })
  .named("ScheduleTrigger");

const ScheduleRow = t
  .object({
    id: t.string(),
    name: t.string(),
    enabled: t.boolean(),
    target: TargetKind,
    targetId: t.string(),
    targetName: t.optional(t.string()).describe("Left out when the task or collection no longer exists."),
    triggers: t.array(Trigger),
    nextDueUtc: t.optional(utc("When it fires next, worked out by the host.")),
    due: t.boolean(),
    reason: t.string().describe("Why it is or isn't due, in words."),
    lastRunUtc: t.optional(utc("When it last ran.")),
    lastOutcome: t.optional(t.string()),
    chain: t.array(t.string()).describe("The entries that start after this one succeeds, by id."),
  })
  .named("ScheduleRow");

const ScheduleEdit = t
  .object({
    id: t.optional(t.string()).describe("Left out for a new entry."),
    name: t.string(),
    enabled: t.boolean(),
    target: TargetKind,
    targetId: t.string(),
    triggers: t.array(Trigger).describe("One to eight."),
  })
  .named("ScheduleEdit");

// ---- runs, drafts, examples, settings ----

const RunRow = t
  .object({
    id: t.string(),
    target: TargetKind,
    name: t.string(),
    trigger: t.string().describe("manual, or what started it."),
    startedUtc: utc("When it started."),
    endedUtc: t.optional(utc("When it ended; left out while it runs or waits.")),
    success: t.optional(t.boolean()).describe("Left out until it ends."),
    summary: t.optional(t.string()),
    parked: t
      .optional(
        t
          .object({
            resumeAtUtc: utc("When the wait ends."),
            reason: t.string(),
            stepLabel: t.string(),
            taskName: t.string(),
            due: t.boolean(),
          })
          .named("RunParked"),
      )
      .describe("Set while the run waits outside any process."),
  })
  .named("RunRow");

const StepState = t
  .object({
    status: t.enum(["running", "paused", "passed", "healed", "skipped", "failed"]).named("StepRunStatus"),
    message: t.optional(t.string()).describe("Never what a masked step typed."),
  })
  .named("StepRunState");

const FlowDraft = t
  .object({
    featureText: t.string(),
    provider: t.string().describe("Who wrote it: a provider, or 'your edit'."),
    attempts: t.integer(),
    canInsert: t.boolean(),
    collectionName: t.optional(t.string()),
    diagnostics: t.array(
      t
        .object({
          severity: t.enum(["warning", "error"]).named("FlowProblemSeverity"),
          line: t.integer(),
          message: t.string(),
        })
        .named("FlowProblem"),
    ),
    tasks: t.array(
      t
        .object({ name: t.string(), steps: t.array(t.string()).describe("One line per step, indented by depth.") })
        .named("FlowDraftTask"),
    ),
    datasets: t.array(t.object({ name: t.string(), rows: t.integer() }).named("FlowDraftDataset")),
  })
  .named("FlowDraftView");

const WindowBounds = t
  .object({ left: t.optional(t.integer()), top: t.optional(t.integer()), width: t.integer(), height: t.integer() })
  .named("SidebarWindowBounds")
  .describe(
    "The detached sidebar's normal bounds, never those of a maximised or minimised window; left and top are left out until it has been placed.",
  );

const LogLines = t
  .object({
    logId: t.string().describe("This run of the host: a new one numbers its lines from 1 again."),
    firstSequence: t.integer().describe("The number of lines[0]; each line after it is one higher."),
    lines: t.array(t.string()).describe("Oldest first, each one line of text; the first of a message is stamped [HH:mm:ss]."),
  })
  .named("LogLines");

/** The one contract both sides are typed by: the renderer's host hooks and the backend's methods. */
export default defineContract({
  name: "Automata",
  namespace: "Automata.Contract",
  methods: {
    "automata.collection.create": {
      params: t.object({ name: t.string() }),
      result: Done,
      description: "Adds an empty collection (was createCollection).",
    },
    "automata.collection.rename": {
      params: t.object({ collectionId: t.string(), name: t.string() }),
      result: Done,
      description: "Renames a collection (was renameCollection).",
    },
    "automata.collection.duplicate": {
      params: CollectionRef,
      result: Done,
      description: "Copies a collection and its tasks (was duplicateCollection).",
    },
    "automata.collection.delete": {
      params: CollectionRef,
      result: Done,
      description: "Deletes a collection; the renderer has asked first (was deleteCollection).",
    },
    "automata.collection.saveSettings": {
      params: t.object({ collectionId: t.string(), settings: EngineSettings }),
      result: Done,
      description: "Replaces the collection's engine settings (was saveCollectionSettings).",
    },
    "automata.collection.run": {
      params: t.object({ collectionId: t.string(), allowRepair: t.boolean() }),
      result: Done,
      description: "Starts every task of the collection in order (was runCollection).",
    },

    "automata.task.create": {
      params: t.object({ collectionId: t.string(), name: t.string() }),
      result: Done,
      description: "Adds an empty task (was createTask).",
    },
    "automata.task.save": {
      params: t.object({ task: Task }),
      result: Done,
      description:
        "Replaces the whole task; what the store made of it comes back in automata.collections (was saveTask). See TaskStep.withheld and TaskInputField.withheld for masked steps.",
    },
    "automata.task.rename": {
      params: t.object({ taskId: t.string(), name: t.string() }),
      result: Done,
      description: "Renames a task (was renameTask).",
    },
    "automata.task.move": {
      params: t.object({ taskId: t.string(), toCollectionId: t.string() }),
      result: Done,
      description: "Moves a task to another collection (was moveTask).",
    },
    "automata.task.duplicate": {
      params: TaskRef,
      result: Done,
      description: "Copies a task (was duplicateTask).",
    },
    "automata.task.delete": {
      params: TaskRef,
      result: Done,
      description: "Deletes a task; the renderer has asked first (was deleteTask).",
    },
    "automata.task.run": {
      params: t.object({ taskId: t.string(), allowRepair: t.boolean() }),
      result: Done,
      description: "Starts one task (was runTask).",
    },
    "automata.task.feature": {
      params: TaskRef,
      result: t.object({
        feature: t
          .nullable(
            t
              .object({
                taskName: t.string(),
                featureText: t.string().describe("What a masked step types is left out."),
                isLossy: t.boolean(),
                reasons: t.array(t.string()).describe("Why Gherkin can't hold all of it."),
              })
              .named("FeatureView"),
          )
          .describe("Null when the task no longer exists."),
      }),
      description: "The task written as Gherkin (was getFeature and onFeatureView).",
    },

    "automata.run.continue": {
      params: NoParams,
      result: Done,
      description: "Resumes the paused run (was continueRun).",
    },
    "automata.run.cancel": {
      params: NoParams,
      result: Done,
      description:
        "Stops the task or collection run, and a recording at a gap that belongs to it (was cancelRun). A free-text run goes on.",
    },
    "automata.ai.run": {
      params: t.object({ instruction: t.string() }),
      result: Done,
      description: "Starts the free-text AI run on the target page (was run).",
    },
    "automata.ai.cancel": {
      params: NoParams,
      result: Done,
      description: "Stops whichever run is live, the AI's or a task's (was cancel).",
    },

    "automata.recording.start": {
      params: NoParams,
      result: Done,
      description: "Starts recording a task on the target page (was record).",
    },
    "automata.recording.startAtGap": {
      params: t.object({
        taskId: t.string(),
        parentStepId: t.nullable(t.string()).describe("Null at the top level."),
        index: t.integer().describe("Where among the parent's substeps the recorded steps go."),
        nextStepId: t
          .nullable(t.string())
          .describe("The step the run pauses before; null when the gap is the task's end."),
      }),
      result: Done,
      description:
        "Runs the task up to a gap and records there; the steps come as automata.recording.gapRecorded (was recordAtGap).",
    },
    "automata.recording.stop": {
      params: t.object({
        taskId: t.nullable(t.string()).describe("The task to append to; null saves a new one."),
        collectionId: t.nullable(t.string()).describe("Where a new task goes."),
        name: t.nullable(t.string()).describe("A new task's name; null for the default."),
      }),
      result: Done,
      description: "Ends the recording and saves its steps; at a gap the parameters are ignored (was stopRecord).",
    },

    "automata.harvest.pick": {
      params: t.object({
        mode: t.enum(["row", "field"]).named("HarvestPickMode"),
        itemSelector: t.nullable(t.string()).describe("field: the row the value is picked inside."),
      }),
      result: Done,
      description: "Waits for a click on the target page, answered by automata.harvest.picked (was pickHarvest).",
    },
    "automata.harvest.cancelPick": {
      params: NoParams,
      result: Done,
      description: "Stops waiting for a pick (was cancelHarvestPick).",
    },

    "automata.flow.draft": {
      params: t.object({ description: t.string() }),
      result: Done,
      description: "Has the LLM draft steps from a description, into automata.flow (was draftFlow).",
    },
    "automata.flow.compile": {
      params: t.object({ featureText: t.string() }),
      result: Done,
      description: "Checks the edited feature text and makes it the draft; no LLM (was compileFlow).",
    },
    "automata.flow.insert": {
      params: NoParams,
      result: Done,
      description: "Saves the draft as a collection, its tasks and its datasets (was insertFlow).",
    },

    "automata.schedule.save": {
      params: t.object({ entry: ScheduleEdit }),
      result: t.object({
        error: t.nullable(t.string()).describe("Why it wasn't saved, to show at the entry; null when it was."),
      }),
      description:
        "Adds or replaces a schedule entry; its last run and due time stay the host's (was saveScheduleEntry).",
    },
    "automata.schedule.delete": {
      params: t.object({ entryId: t.string() }),
      result: Done,
      description: "Removes a schedule entry; the log names any that waited for it (was deleteScheduleEntry).",
    },
    "automata.schedule.refresh": {
      params: NoParams,
      result: Done,
      description: "Reads the schedule again and works out what is due now (was getSchedule).",
    },

    "automata.runs.refresh": {
      params: NoParams,
      result: Done,
      description: "Reads the run history again, with runs started elsewhere (was getRuns).",
    },
    "automata.runs.openLogs": {
      params: NoParams,
      result: Done,
      description: "Opens the run logs folder in File Explorer (was openRuns).",
    },

    "automata.datasets.refresh": {
      params: NoParams,
      result: Done,
      description: "Reads the dataset list again (was getDatasets).",
    },
    "automata.datasets.import": {
      params: t.object({ paths: t.array(t.string()).describe("The .csv and .json files chosen.") }),
      result: Done,
      timeoutMs: FILE_TIMEOUT_MS,
      description: "Imports files as datasets, replacing those of the same name (was importDataset).",
    },
    "automata.datasets.export": {
      params: t.object({ name: t.string(), path: t.string() }),
      result: Done,
      timeoutMs: FILE_TIMEOUT_MS,
      description: "Writes a dataset to a file; its name is the one to suggest (was exportDataset).",
    },

    "automata.archive.suggestName": {
      params: t.object({
        collectionId: t.nullable(t.string()),
        taskId: t.nullable(t.string()),
      }),
      result: t.object({
        fileName: t.nullable(t.string()).describe("Null when there is nothing to export: show no dialog, the log says why."),
      }),
      description:
        "The file name the save dialog starts with: a collection's, a task's, or the workspace's when both are null.",
    },
    "automata.archive.export": {
      params: t.object({
        collectionId: t.nullable(t.string()).describe("Set this or taskId."),
        taskId: t.nullable(t.string()),
        path: t
          .string()
          .describe(
            "Its extension is the format: .automata.zip, .automata.json, or .json for a Chrome Recorder flow (a task only).",
          ),
      }),
      result: Done,
      timeoutMs: FILE_TIMEOUT_MS,
      description: "Exports one collection or task (was export).",
    },
    "automata.archive.import": {
      params: t.object({ path: t.string().describe("An Automata .zip or .json, or a Chrome Recorder .json.") }),
      result: Done,
      timeoutMs: FILE_TIMEOUT_MS,
      description: "Imports whatever the file holds, a whole workspace included (was import and importWorkspace).",
    },
    "automata.archive.exportWorkspace": {
      params: t.object({ path: t.string().describe("An .automata.json.") }),
      result: Done,
      timeoutMs: FILE_TIMEOUT_MS,
      description: "Exports every collection, dataset and schedule (was exportWorkspace).",
    },

    "automata.collections.refresh": {
      params: NoParams,
      result: Done,
      timeoutMs: FILE_TIMEOUT_MS,
      description: "Reads the store again; the first call after a start adds any missing example (was getState).",
    },
    "automata.demos.survey": {
      params: NoParams,
      result: Done,
      description: "Compares the examples with the ones this build ships, into automata.demos (was surveyDemos).",
    },
    "automata.demos.regenerate": {
      params: NoParams,
      result: Done,
      timeoutMs: FILE_TIMEOUT_MS,
      description: "Puts every example back to the version this build ships, then answers (was regenerateDemos).",
    },

    "automata.settings.openVault": {
      params: t.object({
        setting: t.nullable(t.string()).describe("The setting to open at; null for Automata's tab."),
      }),
      result: Done,
      description: "Opens MindAttic Vault, the only place keys and engine defaults are edited (was openVault).",
    },
    "automata.settings.openDataFolder": {
      params: NoParams,
      result: Done,
      description: "Shows the database file in File Explorer (was openDataFolder).",
    },
    "automata.settings.saveLayout": {
      params: t.object({
        sidebarWidth: t.optional(t.number()),
        panelDetached: t.optional(t.boolean()),
        panelWindow: t.optional(WindowBounds),
      }),
      result: Done,
      description:
        "Remembers where the sidebar is; a field left out stays (was togglePanelDetached and the window's own saving).",
    },

    "automata.target.attach": {
      params: t.object({
        targetId: t.string().describe("The target view's DevTools target id: the only page to attach to."),
        debugPort: t
          .optional(t.integer())
          .describe("The DevTools port the app really has open on 127.0.0.1; left out when it has none."),
      }),
      result: t.object({
        error: t.nullable(t.string()).describe("Why the engine can't drive the page; null when it can."),
      }),
      timeoutMs: 60_000,
      description:
        "Connects the engine to the target view on the app's DevTools port. Main calls it each time the view is made anew and each time a host connects.",
    },

    "automata.log.read": {
      params: t.object({ after: t.integer().describe("Lines numbered above this; 0 for all the host still holds.") }),
      result: LogLines,
      description: "The log so far, for a window that just opened; automata.log.lines carries the rest.",
    },
    "automata.log.write": {
      params: t.object({ line: t.string() }),
      result: Done,
      description:
        "Logs what only the renderer knows: a refused or typed navigation, or a sidebar that could not be moved.",
    },
  },

  state: {
    "automata.collections": t
      .object({
        collections: t.array(Collection),
        demoCollectionId: t.nullable(t.string()).describe("The generated Demos collection; null when there is none."),
      })
      .named("CollectionsState")
      .describe("The whole tree (was onState and onTaskChanged)."),

    "automata.run": t
      .object({
        running: t.boolean().describe("A task, a collection or the AI is running (was onRunState)."),
        pausedStepId: t.nullable(t.string()).describe("The step automata.run.continue resumes (was onPaused)."),
        steps: t
          .record(StepState)
          .describe("By step id; cleared when a run starts, kept when it ends (was onStepEvent)."),
        lockReason: t
          .nullable(t.string())
          .describe("Why the target page's address bar is locked, recording included; null when it isn't."),
      })
      .named("RunState"),

    "automata.recording": t
      .object({
        active: t.boolean().describe("Was onRecordingState."),
        steps: Steps.describe("What has been recorded so far; empty when not recording (was onRecordedSteps)."),
      })
      .named("RecordingState"),

    "automata.target": t
      .object({
        attached: t.boolean().describe("The engine can record on and drive the target page."),
        error: t.nullable(t.string()).describe("Why it can't; null while it can or hasn't tried."),
      })
      .named("TargetState"),

    "automata.flow": t
      .object({
        drafting: t.boolean().describe("The LLM is writing; false again on a failure (was onDraftFailed)."),
        draft: t
          .nullable(FlowDraft)
          .describe("The draft automata.flow.insert would save; null when there is none (was onFlowDraft)."),
      })
      .named("FlowState"),

    "automata.schedule": t
      .object({
        entries: t.array(ScheduleRow),
        timeZones: t.array(t.object({ id: t.string(), label: t.string() }).named("TimeZoneOption")),
        localTimeZoneId: t.string(),
      })
      .named("ScheduleState")
      .describe("Was onSchedule."),

    "automata.runs": t
      .object({ runs: t.array(RunRow).describe("The latest 25, newest first.") })
      .named("RunsState")
      .describe("Was onRuns."),

    "automata.datasets": t
      .object({
        datasets: t.array(
          t.object({ name: t.string(), columns: t.array(t.string()), rows: t.integer() }).named("DatasetRow"),
        ),
      })
      .named("DatasetsState")
      .describe("Was onDatasets."),

    "automata.demos": t
      .object({
        root: t.string().describe("The folder the example pages are written to."),
        items: t.array(
          t
            .object({
              key: t.string(),
              name: t.string(),
              state: t.enum(["missing", "current", "stale", "edited"]).named("DemoStatus"),
              taskId: t.optional(t.string()),
            })
            .named("DemoRow"),
        ),
      })
      .named("DemosState")
      .describe("Unset until the first automata.demos.survey (was onDemoSurvey)."),

    "automata.settings": t
      .object({
        provider: t.string().describe("The chosen LLM provider's name."),
        anyKeyConfigured: t.boolean().describe("Whether any provider has a key; never the key itself."),
        theme: t.enum(["dark", "light"]).named("AutomataTheme"),
        borderRadius: t.integer().describe("Pixels."),
        engineDefaults: t.optional(EngineSettings),
        engineFloor: EngineFloor,
        sidebarWidth: t.number(),
        panelDetached: t.boolean(),
        panelWindow: WindowBounds,
      })
      .named("SettingsState")
      .describe("Republished when a save in MindAttic Vault changes them (was onSettings)."),
  },

  events: {
    "automata.log.lines": LogLines,

    "automata.run.taskStarted": t
      .object({ collectionId: t.string(), taskId: t.string() })
      .named("RunTaskStarted")
      .describe("A collection's run reached this task: show and select it (was onTaskStarted)."),

    "automata.recording.gapRecorded": t
      .object({
        taskId: t.string(),
        parentStepId: t.nullable(t.string()),
        index: t.integer(),
        steps: Steps,
      })
      .named("GapRecorded")
      .describe("The steps recorded at a gap, for the renderer to place and save (was onGapRecorded)."),

    "automata.harvest.picked": t
      .object({
        ok: t.boolean(),
        error: t.optional(t.string()),
        selector: t.optional(t.string()).describe("Left out when the value is the row itself."),
        count: t.optional(t.integer()).describe("row: how many items match."),
        href: t.optional(t.string()).describe("field: the link's address; left out when it is no link."),
        resolves: t.optional(t.integer()).describe("field: the rows that have it, of total."),
        total: t.optional(t.integer()),
      })
      .named("HarvestPicked")
      .describe("The answer to automata.harvest.pick (was onHarvestPick)."),
  },
});
