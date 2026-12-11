// Copyright (c) GooGuTeam. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading;
using osu.Framework.Graphics;

namespace osu.Framework.Development
{
    /// <summary>
    /// Controls how a <see cref="Drawable"/> which throws an exception while being loaded is handled.
    /// </summary>
    public static class LoadErrorHandling
    {
        /// <summary>
        /// Whether a <see cref="Drawable"/> which throws while loading should be isolated and replaced with a placeholder drawable.
        /// </summary>
        /// <remarks>
        /// The initial value is <see cref="DebugUtils.IsDebugBuild"/> on non-test runs, but a <see cref="Platform.GameHost"/>
        /// overwrites it from the <c>LoadErrorPlaceholders</c> framework setting (which defaults to enabled outside test runs)
        /// and keeps it in sync with that setting. Note that tests which intend to verify the placeholder behavior have to
        /// enable this explicitly, while tests which intend to verify that a load failure is reported have to leave it
        /// disabled (the default under a test harness).
        /// </remarks>
        public static bool Enabled
        {
            get => enabled && !suppressed.Value;
            set => enabled = value;
        }

        private static bool enabled = DebugUtils.IsDebugBuild && !DebugUtils.IsNUnitRunning;
        private static readonly AsyncLocal<bool> suppressed = new AsyncLocal<bool>();

        // Export failures must propagate without disabling the live host's error boundary.
        // Setting an AsyncLocal copies the execution context's value map, so nested scopes leave it alone.
        internal static IDisposable Suppress() => suppressed.Value ? nested_scope : new SuppressionScope();

        private static readonly IDisposable nested_scope = new NestedSuppressionScope();

        private sealed class NestedSuppressionScope : IDisposable
        {
            public void Dispose()
            {
            }
        }

        private sealed class SuppressionScope : IDisposable
        {
            private readonly bool previous = suppressed.Value;

            public SuppressionScope() => suppressed.Value = true;

            public void Dispose() => suppressed.Value = previous;
        }

        /// <summary>
        /// Whether a load failure is currently being isolated on this thread.
        /// </summary>
        /// <remarks>
        /// Isolating a failure runs synchronously, and reaches out to code which can load further components on the spot, in any container:
        /// the logger notifies its listeners of the failure, the <see cref="PlaceholderFactory"/> builds the placeholder, and the placeholder is
        /// loaded. When the failure has a common cause (a broken dependency, or resources every component relies on), those components fail as
        /// well. A failure while another one is being isolated is therefore discarded without a placeholder, and without notifying log listeners:
        /// isolating it in turn would only trigger the next failure, until the stack overflows.
        /// <para>
        /// This is tracked per thread rather than per execution context, as isolation is synchronous. Work it starts asynchronously runs later,
        /// outside of it, and its failures are isolated on their own terms.
        /// </para>
        /// </remarks>
        internal static bool IsIsolating => isolationDepth > 0;

        [ThreadStatic]
        private static int isolationDepth;

        /// <summary>
        /// Marks a load failure as being isolated on this thread, until the returned scope is disposed (see <see cref="IsIsolating"/>).
        /// </summary>
        internal static IsolationScope BeginIsolation()
        {
            isolationDepth++;
            return new IsolationScope();
        }

        internal readonly struct IsolationScope : IDisposable
        {
            public void Dispose() => isolationDepth--;
        }

        /// <summary>
        /// An optional factory used to create the placeholder drawable which replaces a failed component.
        /// </summary>
        /// <remarks>
        /// Defaults to <see langword="null"/>, in which case a <see cref="LoadErrorPlaceholder"/> is used.
        /// This is the intended hook for games which want to present load failures in their own style (or report them elsewhere),
        /// and can be set once at startup.
        /// </remarks>
        public static Func<Drawable, Exception, Drawable>? PlaceholderFactory { get; set; }
    }
}
