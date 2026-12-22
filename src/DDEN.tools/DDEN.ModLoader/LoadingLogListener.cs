using System;
using System.Globalization;
using BepInEx.Logging;

namespace DDEN.ModLoader
{
    // This listener only consumes strings emitted by the loader. It never inspects
    // plugin objects, calls their ToString(), or waits for the progress window.
    internal sealed class LoadingLogListener : ILogListener
    {
        private static LoadingLogListener _listener;
        private readonly object _gate = new object();
        private string _current;
        private volatile bool _finished;

        internal static void Attach()
        {
            if (_listener != null) return;
            var listener = new LoadingLogListener();
            Logger.Listeners.Add(listener);
            _listener = listener;
        }

        public void LogEvent(object sender, LogEventArgs eventArgs)
        {
            if (_finished) return;
            try { Accept(eventArgs?.Source?.SourceName, eventArgs?.Data); }
            catch { /* Progress reporting must never change the loader result. */ }
        }

        internal void Accept(string source, object data)
        {
            if (_finished || source != "BepInEx" || !(data is string message) || message.Length > 4096) return;
            lock (_gate)
            {
                if (_finished) return;
                if (message == "Chainloader started") LoadingProgress.BeginPlugins(0);
                else if (TryReadCandidateCount(message, out int count)) LoadingProgress.BeginPlugins(count);
                else if (message.StartsWith("Loading [", StringComparison.Ordinal) && message.EndsWith("]", StringComparison.Ordinal))
                {
                    FinishCurrent();
                    _current = message.Substring(9, message.Length - 10);
                    LoadingProgress.BeginPlugin(_current);
                }
                else if (message == "Chainloader startup complete")
                {
                    FinishCurrent();
                    _finished = true;
                    LoadingProgress.Complete();
                }
                else if (message == "Error occurred starting the game")
                {
                    _finished = true;
                    LoadingProgress.Fail("模组加载器报告启动失败，请查看 BepInEx/LogOutput.log。");
                }
            }
        }

        private void FinishCurrent()
        {
            if (_current == null) return;
            LoadingProgress.CompletePlugin(_current);
            _current = null;
        }

        internal static bool TryReadCandidateCount(string message, out int count)
        {
            count = 0;
            int separator = message?.IndexOf(' ') ?? -1;
            if (separator < 1 || separator > 6) return false;
            string suffix = message.Substring(separator);
            return (suffix == " plugins to load" || suffix == " plugin to load")
                && int.TryParse(message.Substring(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out count)
                && count >= 0 && count <= 100000;
        }

        // Do not mutate Logger.Listeners from inside its own event dispatch.
        // Once finished this listener performs only the volatile flag check.
        public void Dispose() { _finished = true; }
    }
}
