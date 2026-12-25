using HowdySim.Game;

var app = new App(); string Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
int w = int.Parse(Arg("--width") ?? "1600"), h = int.Parse(Arg("--height") ?? "900"); Crash.Silent = Arg("--script") != null; Crash.Watch();
try { Warmup.Start(); if (Arg("--script") is { } file) app.RunScript(File.ReadAllLines(file), w, h, args.Contains("--visible")); else app.Play(w, h); }
catch (Exception e) { Crash.Down(e); Environment.Exit(1); }
