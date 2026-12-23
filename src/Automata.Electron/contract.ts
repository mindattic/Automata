import { defineContract, t } from "@mindattic/electron-bridge/contract";

/** The one contract both sides are typed by: the renderer's host hooks and the backend's methods. */
export default defineContract({
  name: "Automata",
  namespace: "Automata.Contract",
  methods: {
    "app.greet": {
      params: t.object({ name: t.string() }),
      result: t.object({ text: t.string() }),
      description: "Greets the name and counts the greeting.",
    },
  },
  state: {
    "app.status": t.object({
      startedAt: t.string().describe("ISO 8601 UTC time."),
      greetings: t.integer(),
    }),
  },
});
