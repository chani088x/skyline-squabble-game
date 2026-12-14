using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SkylineSquabble.App
{
    /// <summary>
    /// Keeps a record of what went wrong while the game ran: every exception and error message, with
    /// when and where, so a player can send the file when reporting a problem. Nothing is sent
    /// anywhere; the record stays on the player's computer. Story 029.
    /// The counting and wording are separate from the file, so they can be tested without one.
    /// </summary>
    public sealed class ErrorLog : IDisposable
    {
        /// <summary>Entries written in one run. A fault that fires every frame must not fill the disk.</summary>
        public const int MaxEntriesPerRun = 200;

        /// <summary>Lines of a stack trace kept for each entry.</summary>
        public const int MaxStackLines = 12;

        const int MaxRecent = 20;

        readonly object _gate = new object();
        readonly Action<string> _write;
        readonly Func<string> _context;
        readonly List<string> _recent = new List<string>();
        string _lastMessage;
        int _repeats;
        bool _listening;

        /// <param name="write">Receives each finished entry; a file in the game, a list in a test.</param>
        /// <param name="context">A few words on where the game is, such as the scene; may be null.</param>
        public ErrorLog(Action<string> write, Func<string> context)
        {
            _write = write;
            _context = context;
        }

        /// <summary>Exceptions seen this run, repeats included.</summary>
        public int ExceptionCount { get; private set; }

        /// <summary>Error messages seen this run that were not exceptions.</summary>
        public int ErrorCount { get; private set; }

        /// <summary>Entries passed on to be written this run.</summary>
        public int EntriesWritten { get; private set; }

        /// <summary>The first line of the most recent problems, newest last.</summary>
        public IReadOnlyList<string> Recent => _recent;

        /// <summary>Starts recording what Unity logs. Safe to call twice.</summary>
        public void Listen()
        {
            if (!_listening)
            {
                _listening = true;
                Application.logMessageReceivedThreaded += OnLog;
            }
        }

        public void Dispose()
        {
            if (_listening)
            {
                _listening = false;
                Application.logMessageReceivedThreaded -= OnLog;
            }
        }

        void OnLog(string condition, string stackTrace, LogType type)
        {
            Record(condition, stackTrace, type, DateTime.UtcNow);
        }

        /// <summary>Counts one log message and, if it is a problem, writes it down.</summary>
        public void Record(string condition, string stackTrace, LogType type, DateTime utcNow)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert)
            {
                return;
            }

            lock (_gate)
            {
                if (type == LogType.Exception)
                {
                    ExceptionCount++;
                }
                else
                {
                    ErrorCount++;
                }

                string message = condition ?? string.Empty;
                if (message == _lastMessage)
                {
                    // The same fault again: counted, and written as one line when something else follows.
                    _repeats++;
                    return;
                }

                FlushRepeats();
                _lastMessage = message;
                _recent.Add(FirstLine(message));
                if (_recent.Count > MaxRecent)
                {
                    _recent.RemoveAt(0);
                }

                Write(Entry(utcNow, type, _context != null ? SafeContext() : string.Empty, message, stackTrace));
            }
        }

        /// <summary>Writes the pending "repeated" line, if any. Call before the game closes.</summary>
        public void Flush()
        {
            lock (_gate)
            {
                FlushRepeats();
            }
        }

        void FlushRepeats()
        {
            if (_repeats > 0)
            {
                Write("  (repeated " + _repeats + " more times)" + Environment.NewLine);
                _repeats = 0;
            }
        }

        void Write(string text)
        {
            if (_write == null || EntriesWritten >= MaxEntriesPerRun)
            {
                return;
            }

            EntriesWritten++;
            if (EntriesWritten == MaxEntriesPerRun)
            {
                text += "  (no more entries are written this run)" + Environment.NewLine;
            }

            try
            {
                _write(text);
            }
            catch (IOException)
            {
                // The record is a convenience; failing to write it must never stop the game.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        string SafeContext()
        {
            try
            {
                return _context() ?? string.Empty;
            }
            catch (Exception)
            {
                // Asked from any thread, and the answer is only a label.
                return string.Empty;
            }
        }

        /// <summary>One entry as it is written: a heading line, then the first lines of the stack trace.</summary>
        public static string Entry(DateTime utcNow, LogType type, string context, string condition, string stackTrace)
        {
            var text = new System.Text.StringBuilder();
            text.Append(utcNow.ToString("yyyy-MM-dd HH:mm:ss")).Append("Z [").Append(type).Append(']');
            if (!string.IsNullOrEmpty(context))
            {
                text.Append(" [").Append(context).Append(']');
            }

            text.Append(' ').Append(FirstLine(condition)).Append(Environment.NewLine);
            if (!string.IsNullOrEmpty(stackTrace))
            {
                string[] lines = stackTrace.Split('\n');
                int kept = 0;
                foreach (string line in lines)
                {
                    string trimmed = line.Trim();
                    if (trimmed.Length == 0)
                    {
                        continue;
                    }

                    if (kept == MaxStackLines)
                    {
                        text.Append("    ...").Append(Environment.NewLine);
                        break;
                    }

                    text.Append("    ").Append(trimmed).Append(Environment.NewLine);
                    kept++;
                }
            }

            return text.ToString();
        }

        static string FirstLine(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return "(no message)";
            }

            int end = message.IndexOfAny(new[] { '\r', '\n' });
            return end >= 0 ? message.Substring(0, end) : message;
        }
    }

    /// <summary>The file the error record is kept in: one current file and one older one.</summary>
    public static class ErrorLogFile
    {
        /// <summary>When the file passes this size it becomes the older one and a new file starts.</summary>
        public const long MaxBytes = 256 * 1024;

#if AUTOTEST
        const string FileName = "autotest-errors.log";
#else
        const string FileName = "errors.log";
#endif
        const string OlderSuffix = ".old";

        static readonly object Gate = new object();
        static string _path;

        /// <summary>Where the record is. Worked out once, on the main thread.</summary>
        public static string FilePath => _path ??= Path.Combine(Application.persistentDataPath, FileName);

        public static string OlderPath => FilePath + OlderSuffix;

        /// <summary>Adds text to the end of the record, starting a new file when the current one is full.</summary>
        public static void Append(string text)
        {
            lock (Gate)
            {
                string path = FilePath;
                var info = new FileInfo(path);
                if (info.Exists && info.Length + text.Length > MaxBytes)
                {
                    File.Copy(path, OlderPath, true);
                    File.Delete(path);
                }

                File.AppendAllText(path, text);
            }
        }

        /// <summary>Test hook: forgets the record.</summary>
        public static void DeleteAll()
        {
            foreach (string path in new[] { FilePath, OlderPath })
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
    }
}
