using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SkylineSquabble.App;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>The record of exceptions and errors (story 029). No file is touched: entries go to a list.</summary>
    public sealed class ErrorLogTests
    {
        const string Fault = "NullReferenceException: Object reference not set to an instance of an object";
        const string Stack = "SkylineSquabble.Gameplay.GameSimulation.Tick () (at <a>:0)\nSkylineSquabble.Networking.NetSession.Update () (at <b>:0)\n";
        const string Where = "1.0.0 Main";

        static readonly DateTime When = new DateTime(2026, 11, 12, 14, 30, 5, DateTimeKind.Utc);

        List<string> _written;
        ErrorLog _log;

        [SetUp]
        public void CreateLog()
        {
            _written = new List<string>();
            _log = new ErrorLog(_written.Add, () => Where);
        }

        [Test]
        public void Exception_IsCounted_AndWrittenWithWhenWhereAndStack()
        {
            // Act
            _log.Record(Fault, Stack, LogType.Exception, When);

            // Assert
            Assert.AreEqual(1, _log.ExceptionCount);
            Assert.AreEqual(0, _log.ErrorCount);
            Assert.AreEqual(1, _written.Count);
            string[] lines = _written[0].Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            Assert.AreEqual("2026-11-12 14:30:05Z [Exception] [" + Where + "] " + Fault, lines[0]);
            Assert.AreEqual("    SkylineSquabble.Gameplay.GameSimulation.Tick () (at <a>:0)", lines[1]);
            Assert.AreEqual(3, lines.Length);
            Assert.AreEqual(Fault, _log.Recent.Single());
        }

        [Test]
        public void OrdinaryMessages_AndWarnings_AreNotRecorded()
        {
            // Act
            _log.Record("loaded the menu", string.Empty, LogType.Log, When);
            _log.Record("something looks odd", string.Empty, LogType.Warning, When);

            // Assert
            Assert.AreEqual(0, _log.ExceptionCount + _log.ErrorCount);
            Assert.IsEmpty(_written);
        }

        [Test]
        public void ErrorMessage_IsCountedApartFromExceptions()
        {
            // Act
            _log.Record("could not open the port", string.Empty, LogType.Error, When);

            // Assert
            Assert.AreEqual(0, _log.ExceptionCount);
            Assert.AreEqual(1, _log.ErrorCount);
            StringAssert.Contains("[Error]", _written.Single());
        }

        [Test]
        public void SameFault_Repeated_IsWrittenOnce_WithACountWhenSomethingElseFollows()
        {
            // Act
            for (int i = 0; i < 5; i++)
            {
                _log.Record(Fault, Stack, LogType.Exception, When);
            }

            int writtenWhileRepeating = _written.Count;
            _log.Record("a different fault", string.Empty, LogType.Exception, When);

            // Assert
            Assert.AreEqual(1, writtenWhileRepeating, "the repeats are not written one by one");
            Assert.AreEqual(6, _log.ExceptionCount, "but every one is counted");
            Assert.AreEqual(3, _written.Count);
            StringAssert.Contains("repeated 4 more times", _written[1]);
            StringAssert.Contains("a different fault", _written[2]);
        }

        [Test]
        public void Flush_WritesTheRepeatsThatWereStillWaiting()
        {
            // Arrange
            _log.Record(Fault, Stack, LogType.Exception, When);
            _log.Record(Fault, Stack, LogType.Exception, When);

            // Act
            _log.Flush();
            _log.Flush();

            // Assert
            Assert.AreEqual(2, _written.Count, "flushing twice does not write the line twice");
            StringAssert.Contains("repeated 1 more times", _written[1]);
        }

        [Test]
        public void EntriesInOneRun_StopAtTheLimit_ButCountingGoesOn()
        {
            // Act
            int sent = ErrorLog.MaxEntriesPerRun + 50;
            for (int i = 0; i < sent; i++)
            {
                _log.Record("fault number " + i, string.Empty, LogType.Exception, When);
            }

            // Assert
            Assert.AreEqual(ErrorLog.MaxEntriesPerRun, _written.Count);
            Assert.AreEqual(ErrorLog.MaxEntriesPerRun, _log.EntriesWritten);
            Assert.AreEqual(sent, _log.ExceptionCount);
            StringAssert.Contains("no more entries", _written.Last());
        }

        [Test]
        public void LongStackTrace_IsCutShort()
        {
            // Arrange
            string longStack = string.Join("\n", Enumerable.Range(0, ErrorLog.MaxStackLines * 3).Select(i => "Frame" + i + " ()"));

            // Act
            string entry = ErrorLog.Entry(When, LogType.Exception, Where, Fault, longStack);

            // Assert
            string[] lines = entry.Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            Assert.AreEqual(1 + ErrorLog.MaxStackLines + 1, lines.Length, "the heading, the kept lines and a mark that more were left out");
            Assert.AreEqual("    ...", lines.Last());
        }

        [Test]
        public void MessageOfSeveralLines_IsHeadedByItsFirstLine()
        {
            // Act
            string entry = ErrorLog.Entry(When, LogType.Error, string.Empty, "first line\nsecond line", string.Empty);

            // Assert
            Assert.AreEqual("2026-11-12 14:30:05Z [Error] first line" + Environment.NewLine, entry);
        }

        [Test]
        public void WriterThatFails_DoesNotStopTheGame()
        {
            // Arrange
            var failing = new ErrorLog(_ => throw new IOException("the disk is full"), null);

            // Act + Assert
            Assert.DoesNotThrow(() => failing.Record(Fault, Stack, LogType.Exception, When));
            Assert.AreEqual(1, failing.ExceptionCount);
        }

        [Test]
        public void ContextThatFails_IsLeftOut()
        {
            // Arrange
            var log = new ErrorLog(_written.Add, () => throw new InvalidOperationException("not on the main thread"));

            // Act
            log.Record(Fault, string.Empty, LogType.Exception, When);

            // Assert
            Assert.AreEqual("2026-11-12 14:30:05Z [Exception] " + Fault + Environment.NewLine, _written.Single());
        }
    }
}
