import "@mindattic/electron-react/styles.css";
import "@mindattic/electron-shell/styles.css";
import { defineApp, mountApp } from "@mindattic/electron-shell";
import contract from "../../contract";
import { LiveObservation } from "./LiveObservation";
import { HomePage } from "./pages/HomePage";

const app = defineApp({
  name: "Automata",
  pages: [{ id: "home", title: "Home", path: "/", component: HomePage }],
});

mountApp(app, "#root", { contract, role: "electron", frame: { statusBarStart: <LiveObservation /> } });
