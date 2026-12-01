#if DEBUG
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace GuideCat.Dev
{
    /// <summary>
    /// Dev-only in-process driver (ported from WrathAccess). Exposes a loopback HTTP server so an external
    /// driver (Claude, curl) can introspect and drive the live mod/game:
    ///   POST /eval           body = C# expression or statements, run on the main thread against the live
    ///                        game; returns captured output + result/errors. Persist values in V["name"].
    ///   POST /eval/def       body = static member declarations (helpers) added to every later eval.
    ///   POST /eval/clear     drop the helper definitions.
    ///   GET  /speech?since=N lines the mod has spoken since cursor N (we can't hear the TTS).
    ///   POST /reload         hot-swap the module from disk.   GET /module   which generation is live.
    ///   GET  /screenshot     framebuffer to a PNG; returns its path.
    ///   GET  /health         liveness.
    /// plus whatever routes the module registers (<see cref="RegisterRoute"/>).
    ///
    /// Compiled only in DEBUG, and even then inert unless GUIDECAT_DEV=1 or the marker file
    /// <c>devserver.enable</c> sits in the plugin folder (the Debug deploy drops it).
    /// </summary>
    public sealed class DevServer
    {
        public static readonly DevServer Instance = new DevServer();

        public const string EnableEnv = "GUIDECAT_DEV";
        public const string PortEnv = "GUIDECAT_DEV_PORT";
        public const string MarkerFile = "devserver.enable";
        private const int DefaultPort = 8772; // Tangledeep uses 8770 and WrathAccess 8771.

        // Routes the MODULE registers on Load and unregisters on Dispose. handler(method, body, query).
        private readonly Dictionary<string, Func<string, string, string, string>> _moduleRoutes
            = new Dictionary<string, Func<string, string, string, string>>(StringComparer.OrdinalIgnoreCase);
        private readonly object _routeLock = new object();

        public void RegisterRoute(string route, Func<string, string, string, string> handler)
        { lock (_routeLock) _moduleRoutes[route] = handler; }

        public void UnregisterRoute(string route)
        { lock (_routeLock) _moduleRoutes.Remove(route); }

        /// <summary>Run work on the Unity main thread (next Pump) and block for its result: for
        /// module-registered route handlers that touch game state.</summary>
        public string OnMain(Func<string> work, int timeoutSeconds = 30) => OnMainThread(work, timeoutSeconds);

        /// <summary>Feed one spoken line into the /speech ring buffer (the module's speech layer calls
        /// this for every line it speaks).</summary>
        public void TapSpeech(string line) => _speech.Add(line);

        public bool Enabled => _enabled;

        private static bool DevEnabled(out string how)
        {
            how = null;
            if (Environment.GetEnvironmentVariable(EnableEnv) == "1") { how = "env"; return true; }
            try
            {
                if (File.Exists(Path.Combine(Main.ModDir, MarkerFile))) { how = "marker"; return true; }
            }
            catch { }
            return false;
        }

        private sealed class Job
        {
            public Func<string> Work;
            public string Result = "";
            public readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
        }

        private readonly SpeechLog _speech = new SpeechLog();
        private readonly CSharpEvaluator _evaluator = new CSharpEvaluator();
        private readonly ConcurrentQueue<Job> _jobs = new ConcurrentQueue<Job>();
        private DevHttpServer _http;
        private bool _enabled;

        public void Start()
        {
            if (!DevEnabled(out string how)) return;

            int port = DefaultPort;
            string p = Environment.GetEnvironmentVariable(PortEnv);
            if (!string.IsNullOrEmpty(p)) int.TryParse(p, out port);

            try
            {
                _http = new DevHttpServer(port, HandleRequest);
                _http.Start();
                _enabled = true;
                Main.Log?.Log("dev server on http://127.0.0.1:" + port + " (gate: " + how + ")");
            }
            catch (Exception e)
            {
                Main.Log?.Error("dev server failed to start: " + e);
            }
        }

        /// <summary>Run queued main-thread jobs. Called once per frame from the host tick.</summary>
        public void Pump()
        {
            if (!_enabled) return;
            // Keep the player loop (and so this pump, and so /eval) running while the game is unfocused:
            // otherwise the loop can freeze the moment the driver's terminal takes focus.
            UnityEngine.Application.runInBackground = true;
            while (_jobs.TryDequeue(out Job job))
            {
                try { job.Result = job.Work() ?? ""; }
                catch (Exception e) { job.Result = "[host error] " + e + "\n"; }
                job.Done.Set();
            }
        }

        private string OnMainThread(Func<string> work, int timeoutSeconds = 30)
        {
            var job = new Job { Work = work };
            _jobs.Enqueue(job);
            if (!job.Done.Wait(TimeSpan.FromSeconds(timeoutSeconds)))
                return "[timeout] main thread did not run the job within " + timeoutSeconds + "s (frozen / not pumping?)\n";
            return job.Result;
        }

        // Runs on the HTTP thread.
        private string HandleRequest(string method, string path, string body)
        {
            string route = path;
            string query = "";
            int q = path.IndexOf('?');
            if (q >= 0) { route = path.Substring(0, q); query = path.Substring(q + 1); }

            if (route == "/eval" && method == "POST")
            {
                if (string.IsNullOrWhiteSpace(body)) return "[empty] POST C# source as the request body\n";
                return OnMainThread(() => _evaluator.Eval(body), 120);
            }

            if (route == "/eval/def" && method == "POST")
                return OnMainThread(() => _evaluator.Define(body), 120);

            if (route == "/eval/clear" && method == "POST")
                return OnMainThread(() => _evaluator.ClearPrelude());

            if (route == "/screenshot" && method == "GET")
                return Screenshot();

            if (route == "/reload" && method == "POST")
                return OnMainThread(() =>
                {
                    string result = Modularity.ModuleLoader.Reload();
                    _evaluator.Reset(); // next eval binds against the fresh generation
                    return result;
                }, 60);

            if (route == "/module" && method == "GET")
                return Modularity.ModuleLoader.Describe();

            Func<string, string, string, string> moduleHandler;
            lock (_routeLock) _moduleRoutes.TryGetValue(route, out moduleHandler);
            if (moduleHandler != null)
                return moduleHandler(method, body, query);

            if (route == "/speech" && method == "GET")
            {
                long since = 0;
                foreach (string kv in query.Split('&'))
                    if (kv.StartsWith("since=", StringComparison.Ordinal))
                        long.TryParse(kv.Substring("since=".Length), out since);
                string lines = _speech.Render(since, out long next);
                return "cursor: " + next + "\n" + lines;
            }

            if (route == "/health" || route == "/") return "ok\n";

            return "[404] " + method + " " + route + "\n";
        }

        // ScreenCapture writes asynchronously over the next frame(s): trigger on the main thread, then wait
        // here (HTTP thread) for the file to appear and its size to settle.
        private string Screenshot()
        {
            string shot = Path.Combine(Path.GetTempPath(), "guidecat_shot.png");
            OnMainThread(() =>
            {
                try { if (File.Exists(shot)) File.Delete(shot); } catch { }
                UnityEngine.ScreenCapture.CaptureScreenshot(shot);
                return "requested";
            });

            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (timer.Elapsed.TotalSeconds < 8)
            {
                try
                {
                    if (File.Exists(shot))
                    {
                        long size = new FileInfo(shot).Length;
                        if (size > 0)
                        {
                            Thread.Sleep(60);
                            if (new FileInfo(shot).Length == size) return shot + "\n";
                        }
                    }
                }
                catch { }
                Thread.Sleep(50);
            }
            return "[timeout] screenshot not written within 8s\n";
        }
    }
}
#endif
