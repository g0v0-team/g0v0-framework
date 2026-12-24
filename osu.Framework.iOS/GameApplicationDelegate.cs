// Copyright (c) ppy Pty Ltd <contact@ppy.sh> & GooGuTeam. Licensed under the MIT Licence.
// See the LICENCE & LICENCE-OSU file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using AVFoundation;
using Foundation;
using ManagedBass;
using ManagedBass.Fx;
using ManagedBass.Mix;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Logging;
using SDL;
using UIKit;
using static SDL.SDL3;

namespace osu.Framework.iOS
{
    /// <summary>
    /// Base <see cref="UIApplicationDelegate"/> implementation for osu!framework applications.
    /// </summary>
    public abstract class GameApplicationDelegate : UIResponder, IUIApplicationDelegate, IUISceneDelegate
    {
        private const string output_volume = "outputVolume";

        private static readonly OutputVolumeObserver output_volume_observer = new OutputVolumeObserver();

        // The notification tokens must stay alive for as long as the app is running.
        private readonly List<NSObject> audioSessionObservers = [];

        public IOSGameHost Host { get; private set; } = null!;

        public virtual bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
        {
            return true;
        }

        public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
        {
            mapLibraryNames();

            SDL_SetMainReady();
            SDL_SetiOSEventPump(true);

            configureAudioSession();

            // This method should never block. Luckily for us, `Host.Run` doesn't block for iOS hosts.
            Host = new IOSGameHost();
            Host.Run(CreateGame());
            if (connectionOptions.UrlContexts.IsNotNull())
                OpenUrlContexts(scene, connectionOptions.UrlContexts);
        }

        public void OpenUrlContexts(UIScene scene, NSSet<UIOpenUrlContext> urlContexts)
        {
            foreach (var context in urlContexts)
                Host.Window.TriggerDragDrop(context.Url.Path!);
        }

        public virtual bool OpenUrl(UIApplication app, NSUrl url, NSDictionary options)
        {
            // copied verbatim from SDL: https://github.com/libsdl-org/SDL/blob/d252a8fe126b998bd1b0f4e4cf52312cd11de378/src/video/uikit/SDL_uikitappdelegate.m#L508-L535
            // the hope is that the SDL app delegate class does not have such handling exist there, but Apple does not provide a corresponding notification to make that possible.
            NSUrl? fileUrl = url.FilePathUrl;
            Host.Window.TriggerDragDrop(fileUrl != null ? fileUrl.Path! : url.AbsoluteString!);
            return true;
        }

        public override void BuildMenu(IUIMenuBuilder builder)
        {
            base.BuildMenu(builder);

            // Remove useless menus on iPadOS. This makes it almost match macOS, displaying only "Window" and "Help".
            attemptRemove(UIMenuIdentifier.File.GetConstant());
            attemptRemove(UIMenuIdentifier.Edit.GetConstant());
            attemptRemove(UIMenuIdentifier.Format.GetConstant());
            attemptRemove(UIMenuIdentifier.View.GetConstant());

            void attemptRemove(NSString? name)
            {
                if (name == null)
                    return;

                builder.RemoveMenu(name);
            }
        }

        /// <summary>
        /// Creates the <see cref="Game"/> class to launch.
        /// </summary>
        protected abstract Game CreateGame();

        private static void mapLibraryNames()
        {
            NativeLibrary.SetDllImportResolver(typeof(Bass).Assembly, (_, assembly, path) => NativeLibrary.Load("@rpath/bass.framework/bass", assembly, path));
            NativeLibrary.SetDllImportResolver(typeof(BassFx).Assembly, (_, assembly, path) => NativeLibrary.Load("@rpath/bass_fx.framework/bass_fx", assembly, path));
            NativeLibrary.SetDllImportResolver(typeof(BassMix).Assembly, (_, assembly, path) => NativeLibrary.Load("@rpath/bassmix.framework/bassmix", assembly, path));
            NativeLibrary.SetDllImportResolver(typeof(SDL3).Assembly, (_, assembly, path) => NativeLibrary.Load("@rpath/SDL3.framework/SDL3", assembly, path));
            // osu.Framework's image codecs ship as an embedded framework; its other imports (system libraries) resolve as usual.
            NativeLibrary.SetDllImportResolver(typeof(Game).Assembly, (name, assembly, path) =>
                name == "g0v0.Imaging" ? NativeLibrary.Load("@rpath/g0v0.Imaging.framework/g0v0.Imaging", assembly, path) : IntPtr.Zero);
        }

        private void configureAudioSession()
        {
            var audioSession = AVAudioSession.SharedInstance();

            // iPad has no Ring/Silent switch. Starting in SoloAmbient makes the built-in speaker use the
            // ambient/alert volume bucket and its loudness processing, while Bluetooth/headphone routes are
            // unaffected. Use Playback on iPad so the built-in speaker shares the media volume with other apps.
            // On iPhone, keep obeying the mute switch by default and switch to Playback once the user presses a
            // volume button (see OutputVolumeObserver).
            bool isPad = UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Pad;

            applyCategory(isPad ? AVAudioSessionCategory.Playback : AVAudioSessionCategory.SoloAmbient);

            if (!isPad)
                audioSession.AddObserver(output_volume_observer, output_volume, NSKeyValueObservingOptions.New, 0);

            audioSessionObservers.Add(AVAudioSession.Notifications.ObserveRouteChange((_, _) => logAudioSessionState("route changed")));
            audioSessionObservers.Add(AVAudioSession.Notifications.ObserveInterruption(onInterruption));

            logAudioSessionState(isPad ? "initialised with Playback (iPad)" : "initialised with SoloAmbient (iPhone)");
        }

        private static void applyCategory(AVAudioSessionCategory category)
        {
            NSError? error = AVAudioSession.SharedInstance().SetCategory(category);

            if (error != null)
                Logger.Log($"[iOS audio] Failed to set audio session category to {category}: {error.LocalizedDescription}", level: LogLevel.Important);
        }

        private static void logAudioSessionState(string reason)
        {
            var audioSession = AVAudioSession.SharedInstance();
            string outputs = string.Join(", ", audioSession.CurrentRoute.Outputs.Select(port => $"{port.PortName} ({port.PortType})"));

            Logger.Log($"[iOS audio] {reason}: category={audioSession.Category}, options={audioSession.CategoryOptions}, "
                       + $"outputVolume={audioSession.OutputVolume:0.###}, sampleRate={audioSession.SampleRate:0}, "
                       + $"ioBufferDuration={audioSession.IOBufferDuration:0.####}, outputs=[{outputs}]");
        }

        private static void onInterruption(object? sender, AVAudioSessionInterruptionEventArgs args)
        {
            Logger.Log($"[iOS audio] interruption: type={args.InterruptionType}, reason={args.Reason}");

            // BASS handles activation itself while session management is disabled (see AudioManager.InitBass),
            // but make sure the session is active again after an interruption ends.
            if (args.InterruptionType != AVAudioSessionInterruptionType.Ended)
                return;

            NSError? error = AVAudioSession.SharedInstance().SetActive(true);

            if (error != null)
                Logger.Log($"[iOS audio] Failed to reactivate audio session after interruption: {error.LocalizedDescription}", level: LogLevel.Important);
        }

        private class OutputVolumeObserver : NSObject
        {
            public override void ObserveValue(NSString keyPath, NSObject ofObject, NSDictionary change, nint context)
            {
                switch (keyPath)
                {
                    case output_volume:
                        applyCategory(AVAudioSessionCategory.Playback);
                        logAudioSessionState("volume button pressed (iPhone)");
                        break;
                }
            }
        }
    }
}
