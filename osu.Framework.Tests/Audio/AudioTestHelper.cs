// Copyright (c) ppy Pty Ltd <contact@ppy.sh> & GooGuTeam. Licensed under the MIT Licence.
// See the LICENCE & LICENCE-OSU file in the repository root for full licence text.

using System;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Threading;
using osu.Framework.Allocation;
using osu.Framework.Development;
using osu.Framework.Threading;

namespace osu.Framework.Tests.Audio
{
    internal static class AudioTestHelper
    {
        /// <summary>
        /// Runs an <paramref name="action"/> on a newly created audio thread, and blocks until it has been run to completion.
        /// </summary>
        /// <param name="action">The action to run on the audio thread.</param>
        public static void RunOnAudioThread(Action action)
        {
            using (var _ = StartNewAudioThread(action))
            {
            }
        }

        /// <summary>
        /// Polls <paramref name="condition"/> until it holds or a generous timeout expires.
        /// Prefer this over fixed sleeps when waiting for real-time audio playback state to change,
        /// as a fixed wait does not guarantee the audio thread has made progress on a loaded CI machine.
        /// </summary>
        /// <param name="condition">The condition to wait for. Evaluated repeatedly on the calling thread.</param>
        /// <param name="updateAction">An optional action to run between evaluations, e.g. pumping audio component updates.</param>
        public static void WaitUntil(Func<bool> condition, Action? updateAction = null)
        {
            var stopwatch = Stopwatch.StartNew();

            while (stopwatch.ElapsedMilliseconds < 10000)
            {
                if (condition())
                    return;

                updateAction?.Invoke();

                if (condition())
                    return;

                Thread.Sleep(10);
            }

            updateAction?.Invoke();
        }

        /// <summary>
        /// Runs an <paramref name="action"/> on a newly created audio thread.
        /// </summary>
        /// <param name="action">The action to run on the audio thread.</param>
        /// <returns>An <see cref="InvokeOnDisposal"/> that waits for the thread to stop and rethrows any unhandled exceptions thrown by the <paramref name="action"/>.</returns>
        public static IDisposable StartNewAudioThread(Action action)
        {
            var resetEvent = new ManualResetEvent(false);
            Exception? threadException = null;

            new Thread(() =>
            {
                ThreadSafety.IsAudioThread = true;

                try
                {
                    action();
                }
                catch (Exception e)
                {
                    threadException = e;
                }

                resetEvent.Set();
            })
            {
                Name = GameThread.SuffixedThreadNameFor("Audio")
            }.Start();

            return new InvokeOnDisposal(() =>
            {
                if (!resetEvent.WaitOne(TimeSpan.FromSeconds(10)))
                    throw new TimeoutException();

                if (threadException != null)
                    ExceptionDispatchInfo.Throw(threadException);
            });
        }
    }
}
