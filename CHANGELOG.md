# Change Log

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](http://keepachangelog.com/)
and this project adheres to [Semantic Versioning](http://semver.org/).

<!-- Available types of changes:
### Added
### Fixed
### Changed
### Deprecated
### Removed
### Security
-->

## [Unreleased]

### Fixed

- [SIL.Core, SIL.Windows.Forms] Reading and writing ClearShare image metadata no longer fails with `TagLib.UnsupportedFormatException` when the current culture is Thai. (#1549)

## [20.1.0] - 2026-12-22

### Added

- [SIL.Core] `AtomicFileReplacement`, with `GetTempPath`, `SwapIntoPlace` and `DeleteIfPresent`, for code that writes a file's new contents to a temporary file itself and then swaps it into place, so that an interruption cannot leave the file truncated or missing.

### Fixed

- [SIL.Core] `RobustFile.WriteAllText`, `WriteAllBytes` and `WriteAllLines` no longer leave a file empty, truncated or missing when the process is killed, crashes or loses power part way through. They used to create or empty the file and then write it; now they write the new contents to a temporary file in the same folder and rename it into place, over any existing file, whose permissions it keeps. An interrupted write can leave a `.tmp` file in the folder, and a file watcher sees a rename instead of a change (or instead of the creation of a new file). A file that cannot be replaced without side effects is still written in place: for example, a symbolic link, a file with another hard link, a file that belongs to another user, or a file in a folder where the user may not create or delete files. `WriteAllLines` now also waits until the data is on disk, as the others did. If another process has the file open and lets others write to it, `WriteAllLines` still writes it in place, but now first waits 0.2 seconds for that process to finish. `WriteAllBytes` throws `ArgumentNullException` for null bytes, instead of emptying the file and throwing `NullReferenceException`.
- [SIL.Core] On Windows, `RobustFile.Replace` (and so, normally, `TempFileForSafeWriting`) no longer leaves a moment when there is no file at the destination. It now renames the new file over the old one in a single step. The old file is still what becomes the backup, if one is asked for, and the previous backup now survives a replace that fails. Where a single rename is not possible (for example, for a read-only file or one with alternate data streams), it uses `File.Replace` as before.
- [SIL.Core] `RobustFile.Move` with `overWrite: true` no longer deletes the existing file before it moves the new one into place. It now renames the new file over the old one in a single step, so a process killed part way through leaves one or the other. A move that fails because the source is missing now keeps the existing file, as does one on Windows that fails because the source is in use or may not be moved. Moving a file to its own path no longer deletes it, nor does it normally if the two paths are spelled differently. Where a single rename is not possible (for example, between drives), it deletes the existing file first, as before.
- [SIL.Lift] `Migrator.ReverseMigrateFrom13ToFLEx12` now uses `RobustFile.Replace`, so on Windows it normally no longer leaves a moment when there is no file at the destination, and it retries if a file is in use.
- [SIL.WritingSystems] On Windows, a process killed while saving a writing system or the SLDR cache can no longer leave the file missing.

### Changed

- [SIL.WritingSystems, SIL.Windows.Forms.Keyboarding] Updated icu.net to 4.0.1 (from the 4.0.1-beta.2 prerelease used in 20.0.0), the stable release of that version.

## [20.0.0] - 2026-12-16

### Fixed

- [SIL.Installer] Fixed `Analytics.wxs` persisting a value merely *derived* from the global analytics preference as if it were a genuine per-product decision, when only the global preference existed and no Privacy dialog was ever shown. This permanently shadowed any later "apply globally" change made in another product.
- [SIL.Installer] Fixed `Analytics.wxs` writing the shared `Software\SIL\Analytics\Enabled` registry key (used/referenced by other participating SIL products) when only a product-specific preference existed and the installer's UI ran again with no "apply globally" checkbox ever checked — most commonly during an interactive repair of an already-installed product (also possible on an upgrade, but never on a first-time install, since the faulty condition required a product-specific preference to already exist). In this scenario, the installer's privacy dialog is not shown.
- [SIL.WritingSystems] `IcuRulesCollator` no longer keeps every collator it creates alive until `Sldr.Cleanup()`. A collator nobody references (e.g. one belonging to a writing system of a closed project) can now be garbage collected, and its ICU memory is freed. `Sldr.Cleanup()` still disposes the collators that are alive.
- [SIL.WritingSystems] `Sldr` and `LanguageLookup` can read the langtags JSON when an application on .NET 8 or later is published with NativeAOT or trimmed: the members Newtonsoft.Json reflects over (`AllTagEntry` and its converter) are now kept.

### Changed

- [SIL.WritingSystems, SIL.Windows.Forms.Keyboarding] Updated icu.net to 4.0.1-beta.2, which closes the native ICU collator when a `RuleBasedCollator` is disposed or finalized.

## [19.0.0] - 2026-11-23

### Added

- [SIL.Windows.Forms.Scripture] Added `net8.0-windows` target.
- [SIL.Installer] Added an opt-in `LAUNCHED_VIA_BOOTSTRAPPER` MSI property that `AnalyticsNavigation.wxs` honors to skip `LicenseAgreementDlg`, for products whose Burn bootstrapper already displays its own EULA before chaining the MSI (avoids showing the license twice). See `build/README.md` for how to wire it from your bootstrapper's `.wxs`.
- [SIL.Windows.Forms.Widgets] Added WrappingButton: A button that, when its text doesn't fit within MaximumSize.Width, wraps onto additional lines and grows taller instead of growing wider or clipping.

### Fixed

- [SIL.Media] `MediaInfo.Audio`/`.Video` now treat the audio/video stream flagged `default` as the "primary" stream (falling back to the lowest index when none is flagged), instead of always using the lowest-index stream regardless of its flags. (Upstream fix for [rosenbjerg/FFMpegCore#360](https://github.com/rosenbjerg/FFMpegCore/issues/360), picked up via the FFMpegCore bump below.)
- [SIL.Media] `MediaInfo.AnalysisData.Duration` now reflects the longest of every audio, video, and subtitle track plus the container's own duration, rather than just the primary audio/video streams. (Upstream fix for [rosenbjerg/FFMpegCore#361](https://github.com/rosenbjerg/FFMpegCore/issues/361), picked up via the FFMpegCore bump below.)
- [SIL.Media] `MediaInfo.Video.Resolution` is now an empty string (rather than a malformed value like `"x144"`) when ffprobe can't determine a stream's width or height.
- [SIL.Media] `MediaInfo.Audio`/`.Video.Encoding` is now an empty string (rather than `null`) when ffprobe doesn't report a codec name for the stream.
- [SIL.Installer] Fixed `AnalyticsNavigation.wxs`'s header comment, which incorrectly listed `WixUI_Advanced` as a compatible UI set; it has no `LicenseAgreementDlg` (it uses a combined `AdvancedWelcomeEulaDlg`), so the navigation fragment cannot hook it.
- [SIL.Installer] Fixed an `Order` collision in `AnalyticsNavigation.wxs`: the `VerifyReadyDlg`/`Back` "no prior analytics preference" rule fired at the same `Order` as native rows in `WixUI_FeatureTree` and `WixUI_Mondo` that target a different dialog, leaving MSI's tie-break to decide which dialog `Back` actually showed during a repair or update. Verified against the WiX 3.14 SDK's `WixUI_FeatureTree.wxs`/`WixUI_InstallDir.wxs`/`WixUI_Mondo.wxs` sources and renumbered above every native and own `Order` used on that `(Dialog, Control, Event)` triple.
- [SIL.Core] `XmlUtils.ConvertMultiParagraphToSafeXml` converts `"\r\n"` to a single U+2028 line separator on every platform. On Linux and macOS it used to produce two, and on Windows a `"\r\n"` at the very start of the string also produced two.
- [SIL.Core] `DirectoryHelper.AreEquivalent` no longer ignores trailing dots on Linux and macOS, where `foo.` and `foo` are different folders. Windows behavior is unchanged.
- [SIL.Scripture] A versification that lists chapters and verses for a non-canonical book (e.g. `XXA 1:20 2:10` in a project's custom.vrs) now uses those limits for `ScrVers.GetLastChapter`/`GetLastVerse`, `VerseRef.Valid`/`ValidStatus` and verse navigation, instead of always allowing 998 chapters of 998 verses. Non-canonical books it doesn't list are unchanged. A non-canonical book listed as exactly one chapter with one verse (e.g. `XXA 1:1`) is still treated as unlisted, because saved versification files already use that line for books they don't list.
- [SIL.Core] On Linux and macOS, `FileLocationUtilities.LocateInProgramFiles` (and `LocateExecutable`, which falls back to it) no longer calls `Debug.Fail` when a folder it searches can't be read, so a Debug build no longer fails there (for example on WSL, where `PATH` includes unreadable Windows folders). On all platforms, such a folder is now logged as a minor event.

### Changed

- [All] Raised the C# language version from 8 to 13. Building libpalaso now requires a compiler that supports C# 13 (.NET 9 SDK, Visual Studio 2022 17.12+, or Rider 2024.3+). Target frameworks and public API are unchanged, but the compiled assemblies differ (for example, a module-level `RefSafetyRulesAttribute` marker).
- [SIL.Windows.Forms.Scripture] `VerseControl`'s copy/paste right-click menu is now a `ContextMenuStrip` on every target (the legacy `ContextMenu` does not exist in .NET 8 WinForms), so it renders in the ToolStrip style. `SetContextMenuLabels` is unchanged.
- [SIL.Windows.Forms] `SILAboutBox`'s left-column controls (version, build date, "Check for Updates" button, "Release Notes" link) now wrap at a width derived from the logo, so long localized text wraps instead of overflowing the column. The "Check for Updates" button grows to fit multi-line text instead of overflowing sideways (unlike `Label`, `Button`'s `AutoSize` doesn't wrap text to a maximum width on its own). Also corrected "Check For Updates" to standard title case ("Check for Updates").
- [SIL.Media] BREAKING CHANGE: Bumped FFMpegCore from 5.5.0 to 6.0.0. `MediaInfo.AnalysisData` exposes FFMpegCore's `IMediaAnalysis` directly, and in 6.0 its stream/chapter/tag collections became read-only (`IReadOnlyList<T>`/`IReadOnlyDictionary<string, string>` instead of mutable `List<T>`/`Dictionary<string, string>`), `ErrorData` was renamed to `StandardError`, and several numeric/string properties on the underlying `MediaStream`/`MediaFormat` types (e.g. `Width`, `Height`, `Channels`, `BitRate`, `CodecName`) became nullable or changed type. Code that uses only `MediaInfo.Audio`/`.Video` is unaffected; code that consumes `MediaInfo.AnalysisData` directly may need updating.
- [SIL.Core.Desktop, SIL.Windows.Forms, SIL.Windows.Forms.Keyboarding] Bumped `L10NSharp`/`L10NSharp.Windows.Forms` from 11.0.1 to 12.0.0, which fixes `XliffLocalizationManagerWinforms.ReapplyLocalizationsToAllComponents`/`RefreshToolTips` aborting a UI language switch after a registered control had been disposed.

## [18.0.0] - 2026-10-12

### Added

- [SIL.WritingSystems] Added `IetfLanguageTag.UseICUForLanguageNames`, so an application can stop `GetLocalizedLanguageName` consulting ICU. It still defaults to whether a native ICU library could be loaded; setting it false makes the name the same whether or not one is installed.
- [SIL.Core] Added a `LanguageForm.CompareTo(LanguageForm, IComparer<string>)` overload, so a caller can choose how the forms are compared (for example with a writing system's collation). The existing `CompareTo(LanguageForm)` still uses the invariant culture.
- [SIL.Core] Added `UnixFilePermissions`, which reads and applies the Unix permission bits of a file and does nothing on platforms that have no such bits, so callers need no platform test of their own.
- [SIL.Windows.Forms.Archiving, SIL.Windows.Forms.DblBundle] Added `net8.0-windows` target.
- [SIL.WritingSystems] Added `net8.0` target. On this target, the library's fixed regular expressions are built at compile time by the `[GeneratedRegex]` source generator. The .NET Framework and .NET Standard targets use cached `Regex` instances created with `RegexOptions.Compiled`.
- [SIL.Core.Desktop] Added a constant (kBrowserCompatibleUserAgent) to RobustNetworkOperation: a browser-like User Agent string that can be used when making HTTP requests to strict servers.
- [SIL.Core] Added an Exception property to NonFatalErrorReportExpected to return the previous reported non-fatal exception.
- [SIL.Media] Added a static PlaybackErrorMessage property to AudioFactory and a public const, kDefaultPlaybackErrorMessage, that will be used as the default message if the client does not set PlaybackErrorMessage.
- [SIL.Windows.Forms] Added KeysExtensions class with the IsNavigationKey extension method.
- [SIL.Core.Desktop] Added IAnalyticsConsent interface.
- [SIL.Windows.Forms.Privacy] Added AnalyticsConsent class, a Registry-based opt-out implementation of IAnalyticsConsent.
- [SIL.Windows.Forms.Privacy] Added PrivacyDlg as a new standard dialog to allow user to control whether analytics tracking is allowed.
- [SIL.Installer] Added new package for common installer components. Initially, this includes a Privacy dialog and code to access the registry entries so users can opt out of analytics data collection.
- [SIL.Core] Added PathUtilities.ParentDirectories extension method.
- [SIL.Core] Added FileLocationUtilities.DistFilesFolderPath property.
- [SIL.Core.Clearshare] Added `MetadataCore.RunUnderTagLibLock(Action)` and `RunUnderTagLibLock<T>(Func<T>)` so callers that use TagLib directly can serialize that access against ClearShare's own metadata reading and writing.
- [SIL.Windows.Forms] Added `SettingsProtectionHelper.SetSettingsProtection` overloads taking a `keepHidden` parameter, so a `Control` or `ToolStripItem` can be marked always-hidden: it stays hidden even while Ctrl+Shift is held to reveal the other protected components. The existing two-parameter overloads are unchanged.

### Fixed

- [All] String searches (`StartsWith`, `EndsWith`, `IndexOf`, `LastIndexOf`) and equality comparisons are now culture-independent (`StringComparison.Ordinal`, or `OrdinalIgnoreCase` where case was already ignored). They compare paths, URLs, identifiers, language tags and markers, and culture-sensitive comparison gave wrong answers in some cultures: e.g. Thai collation ignores punctuation, so `"abc".IndexOf("/")` is 0 under th-TH (BL-16947, the libpalaso side of Bloom's BL-16934).
- [SIL.Core] BREAKING CHANGE (subtle and unlikely): `GlobalMutex` (Windows, and macOS and other platforms that use a named `Mutex`) now recovers from `AbandonedMutexException` in both `Lock()` and `InitializeAndLock()` instead of propagating it, and emits a `Trace.TraceWarning` on recovery. Per the .NET `Mutex` contract the calling thread owns the mutex despite the exception, so the previous behavior aborted a caller that in fact held the lock, and a caller that died on it abandoned the mutex again -- making every later acquisition throw until the last handle closed or the machine was rebooted (FieldWorks LT-21834 and a related shutdown crash). New `Lock(out bool wasAbandoned)` and `InitializeAndLock(out bool createdNew, out bool wasAbandoned)` overloads report the abandonment so callers can revalidate data a dead holder may have left partially written; existing signatures are unchanged. Neither the Linux (`flock`) nor the local-only (`Monitor`) adapter can detect an abandonment, so both always report `false`. That is not the same as none occurring: each takes a `Monitor`, which the CLR does not release when the thread holding it exits, so a dead owner leaves it held and a later waiter blocks rather than being told anything.
- [SIL.WritingSystems] `GlobalWritingSystemRepository` and the SLDR cache now build a file's new contents alongside the old one and swap the two, instead of writing over the live file. Both stores are guarded by a machine-wide mutex that a dying process can abandon, so an interrupted write could leave a definition truncated or, in `GlobalWritingSystemRepository.SaveDefinition`, missing entirely. The previous contents now survive an interrupted write. Where a file system cannot replace one file with another and the target has to be copied over, the contents being displaced are kept beside it until the copy completes, and put back if it does not. Each replacement is built at a path unique to the call, so writers sharing a directory cannot collide on it, and a target that appears after it was found absent is replaced rather than throwing, which used to abandon every writing system still queued behind it.
- [SIL.WritingSystems] `Sldr.GetLdmlFile` delivers an entry to the caller by building it beside their file and swapping it in, rather than copying straight onto it. The caller has no second copy of that file, so an interrupted copy left them with neither their own definition nor a complete one.
- [SIL.WritingSystems] In the SLDR cache, an approved entry supersedes the uid-qualified entry it came from only once the replacement is in place, so an interrupted update can no longer leave the cache with neither, and failing to remove the superseded entry no longer fails the update. `DownloadLanguageTags` records the ETag only after the downloaded tags are in place: recording it first could mark a truncated file as current, and a present file whose ETag matches is never re-fetched.
- [SIL.WritingSystems] Files these stores leave in place keep the permissions they were written with rather than whichever the file system happens to carry over, so a definition or cache entry stays as editable by the group as it was. A writing system seeded from a template is rebuilt rather than copied, since copying carries the template's own permissions, and the SLDR cache entry is built under the shared store's mask.
- [SIL.WritingSystems] Both SLDR cache writers are written through rather than buffered, since the swap that follows is a rename and can complete before the data blocks reach the disk. Whether they actually do is a property of the operating system and the disk, so it is not something a test here can assert.
- [SIL.WritingSystems] A writing system that could not be written to the store stays marked as changed instead of being reported as stored, so a later `Save` tries again rather than the edit being discarded silently.
- [SIL.Core.Clearshare and SIL.Windows.Forms.Clearshare] Made image-metadata reading and writing thread-safe. TagLib#'s `XmpTag` keeps mutable static state (a shared `NameTable` and the `NamespacePrefixes` dictionary) with no internal locking; concurrent metadata operations could corrupt it and then make every subsequent metadata call throw "Operations that change non-concurrent collections must have exclusive access." for the life of the process. All TagLib access is now serialized behind a single process-wide lock.
- [SIL.Windows.Forms] Fixed `Interop.WIA.dll` deployment to provide the AnyCPU build to 64-bit (x64/AnyCPU) consumers instead of the 32-bit-only build.
- [SIL.Core.ClearShare] Fixed `MetadataCore.GetSummaryParagraph` appending the Creator line twice and conditionally appending `RightsStatement` twice when using `CustomLicenseInfo`.
- [SIL.Core] Fixed FontAnalytics exception handling to preserve original stack traces in debug mode.
- [SIL.Windows.Forms.WritingSystems] WritingSystemFromWindowsLocaleProvider no longer crashes when an installed input language has a corrupt Windows installation; it now skips languages whose keyboard layout name cannot be read instead of throwing.
- [SIL.Windows.Forms] Updated ImageToolbox UI to consistently use "image" (not "picture").
- [SIL.Windows.Forms.Keyboarding] Removed Timer-based deferred IME conversion status restore from WindowsKeyboardSwitchingAdapter, which disrupted active Chinese Pinyin IME compositions (LT-22442). Added diagnostic tracing for keyboard switching and IME state.
- [SIL.Windows.Forms] Fixed ImageCropper crash caused by its `Application.Idle` handler never being unsubscribed, so it could fire on a disposed instance
- [SIL.Windows.Forms] Fixed ImageCropper not downscaling tall images before cropping (height condition was checking width)
- [SIL.Windows.Forms] Fixed ImageCropper leaking the temp file and cropping bitmap built for the previous image each time it is given a new one to crop
- [SIL.Windows.Forms] BREAKING CHANGE: Fixed ImageCropper returning a cropped JPEG backed by a `MemoryStream` that had already been disposed, so any later use of the crop (including re-cropping it) failed with a generic GDI+ error. `GetCroppedImage` now returns the cropped bitmap directly, so its `RawFormat` is `MemoryBmp` rather than `Jpeg` and callers that read `RawFormat`, or that call `Image.Save(path)` on the result and rely on the JPEG encoder being chosen implicitly, must now pass an explicit `ImageFormat` (or go through `PalasoImage.Save(path)`, which picks the encoder from the file extension). `GetImage` is unaffected when nothing has been cropped: it now returns the image untouched instead of replacing it with a copy of itself round-tripped through a PNG temp file, so an uncropped image keeps its original format, bit depth and resolution
- [SIL.Media] BREAKING CHANGE (subtle and unlikely): WindowsAudioSession.OnPlaybackStopped now passes itself as the sender instead of a private implementation object, making the event arguments correct.
- [build] Fixed the update-language-data workflow so the generated pull request commit message shows the actual update date instead of a literal `$(date ...)` string.
- [SIL.Archiving] Fixed ArchiveAccessProtocol.GetDocumentationUri failing to create a missing documentation file because the resource lookup stripped the file extension and no longer matched the embedded resource name.
- [SIL.Windows.Forms.Archiving] Fixed formatting of message in ArchivingDlg so that the name of the auxiliary archive upload program (e.g., "RAMP") is displayed.
- [SIL.Windows.Forms] Fixed SettingsLauncherButton never disposing the SettingsProtectionHelper it creates, which left an enabled timer running after the button was disposed. Also removed the button's own unused visibility timer, which had no handler but was posting timer messages for the life of the control.
- [SIL.Windows.Forms] Fixed `SettingsProtectionHelper.Dispose` so that it only touches managed resources when disposing, is safe to call more than once, and no longer disposes the Ctrl+Shift timer explicitly (the timer is owned by the component container that disposes it).
- [SIL.WritingSystems] Fixed `GlobalWritingSystemRepository.Replace` silently failing to update a writing system, after several seconds of retries, when an earlier interrupted update had left a `.localrepoupdate` file behind. It now recovers from the interruption instead of failing on every later attempt, and no longer stalls when the writing system has no file on disk yet.

### Changed

- [All] The CA1310 analyzer rule ("Specify StringComparison for correctness") is now an error, and the .NET analyzers now also run for the net462, net48 and netstandard2.0 targets, so a culture-sensitive string comparison can no longer be added unnoticed.
- [SIL.Core, SIL.Lift] `LanguageForm.CompareTo`, `OptionRef.CompareTo` and `RecordToken<T>.CompareTo` now sort with `StringComparison.InvariantCulture` instead of the current culture, so their order no longer varies with the user's culture. The invariant culture sorts like English, so for users running under an English culture the order is unchanged. (The LDML comparisons in SIL.WritingSystems keep sorting with the current culture, now stated explicitly.)
- [SIL.Windows.Forms] PalasoImage robust load/save helpers now accept additional retry exception types without replacing the built-in retry defaults, and the built-in retry lists were expanded for additional read/save exceptions seen in the wild.
- [SIL.Windows.Forms.TestApp] Restored the Image Toolbox button in the test app dialog.
- [SIL.Core.Desktop, SIL.Core.Desktop.Tests, SIL.Windows.Forms, SIL.Windows.Forms.Tests, SIL.Windows.Forms.Keyboarding, SIL.Windows.Forms.Keyboarding.Tests] BREAKING CHANGE: Upgraded L10NSharp from 8.0.0 to 11.0.1 (to support SIL.Core.Desktop with target `netstandard2.0`), which raises the floor for System.Resources.Extensions (now pinned at 10.0.12 throughout, to avoid a shared-`output/`-folder hazard where every project's build lands in the same folder and whichever version was built last "won", breaking whatever else needed the other one). This release also introduces the separate `L10NSharp.Windows.Forms` package for the first time (split off from `L10NSharp`). Any clients which also use L10nSharp directly must also upgrade to at least 11.0.1, since that's now libpalaso's own floor (the `17.0.0` entries below cover the separate, earlier move to the v9 line, which this supersedes).
- [SIL.Windows.Forms] BREAKING CHANGE: Removed optional moreSelected parameter from ToolStripExtensions.InitializeWithAvailableUILocales method. This parameter was no longer being used. Clients that want to have a More menu item that performs a custom action will now need to add it themselves.
- [SIL.Windows.Forms] BREAKING CHANGE: LocalizationIncompleteDlg's EmailAddressForLocalizationRequests is no longer autopopulated from LocalizationManager. A new optional constructor parameter, emailAddressForLocalizationRequests, can be used instead. If not supplied, the "More information" controls will be hidden.
- [SIL.Core.Desktop] Added an optional userAgentHeader parameter to DoHttpGetAndGetProxyInfo to allow a client to mimic a real browser if necessary.
- [SIL.Media] ISimpleAudioWithEvents now extends ISimpleAudioSession. Technically a breaking change, but the only class in this library that implements it already implemented ISimpleAudioSession. Any custom implementations by clients would very likely have implemented both as well.
- [SIL.Core] Changed the Message property on NonFatalErrorReportExpected (presumably intended for use only in tests) to return the message of the previous reported non-fatal exception if no ordninary non-fatal message has been reported.
- [SIL.Media] In the event of an audio playback error in Windows, the non-fatal exception reported will also include an accompanying (localizable/customizable) user-friendly message.
- [SIL.WritingSystems] Updated embedded langtags.json (api 1.4, 2026-06-09)
- [SIL.WritingSystems] Updated embedded ianaSubtagRegistry.txt (2026-06-14)
- [build] Bump SIL.BuildTasks to 4.0.0 (matching the `SIL.ReleaseTasks` 4.0.0 upgrade — see Security, below) in `build/Palaso.proj`, `l10n/l10n.proj`, and the `SIL.Windows.Forms.TestApp.Installer` build tooling.
- [SIL.Core, SIL.Core.Desktop, SIL.WritingSystems, SIL.Windows.Forms, SIL.Windows.Forms.Archiving, SIL.Windows.Forms.DblBundle, SIL.Windows.Forms.GeckoBrowserAdapter, SIL.Windows.Forms.Scripture, SIL.Windows.Forms.WritingSystems] BREAKING CHANGE (subtle and unlikely): Bump Markdig.Signed from 0.37.0 to 1.4.0, crossing Markdig's own 0.x→1.x SemVer boundary. The ~30 releases in between are almost entirely accumulated parser/renderer bug fixes (pipe tables, emoji, CJK emphasis, autolinks, abbreviations interacting with emphasis, list indentation, and similar edge cases) rather than a deliberate behavior change, and our own Markdown-rendering tests see no difference, but a consumer feeding it markdown this library doesn't itself exercise could see different HTML for the edge cases those fixes touch.

### Removed

- [SIL.Core] Removed the `System.Net.Http` NuGet package reference in favor of a plain framework `<Reference>` on `net462`/`net48` (it's part of the BCL on `netstandard2.0`/`net8.0`, no reference needed there). See Security, below.
- [SIL.Archiving, SIL.Archiving.Tests, SIL.DblBundle, SIL.DblBundle.Tests] Removed the `System.IO.Compression`/`System.IO.Compression.ZipFile` NuGet package references in favor of plain framework `<Reference>`s on `net462`/`net48` (they're part of the BCL on `netstandard2.0`/`net8.0`). See Security, below.
- [SIL.Windows.Forms.Archiving] Removed the unused `System.IO.Compression`/`System.IO.Compression.ZipFile` package references (this project doesn't use those types itself; it only ever needed them transitively through its `SIL.Archiving` reference).
- [SIL.Windows.Forms.WritingSystems] Removed the unused `System.Globalization` package reference; `CultureInfo` and friends are core BCL types on every target framework this project builds for and never needed the package.

### Security

- [build] Upgraded `SIL.ReleaseTasks` from 3.1.1 to 4.0.0. It no longer publicly exports any of its transitive dependencies — which had included a vulnerable `Newtonsoft.Json` (via its own then-current `SIL.Core` reference) past GHSA-5crp-9r3c-p9vr. Neither issue was ever consumer-facing for libpalaso, since every reference to `SIL.ReleaseTasks` here already uses `PrivateAssets="All"` and `SIL.Core`'s own direct `Newtonsoft.Json` reference (13.0.4) always outranked the leaked one in the resolved dependency graph. The practical motivation was different: 3.3.0's now-removed `Microsoft.Build.Tasks.Core` export has no `net462`/`net48` asset, and when consumed via its `netstandard2.0` fallback there it disrupted implicit `WindowsBase`/`System.IO.Packaging` resolution for those TFMs (see SIL.Archiving.Tests) — 4.0.0 no longer exports it, so this needs no special-casing.
- [SIL.Windows.Forms.Keyboarding, SIL.WritingSystems, SIL.WritingSystems.Tests] Upgraded `icu.net` from 3.0.1 to 4.0.0. Per its own changelog, this unifies `Microsoft.Extensions.DependencyModel` at 10.0.9 across every target framework icu.net supports (previously pinned to the ancient 2.0.4 for `net462`/`net48`), which removes two problems: a vulnerable transitive `Newtonsoft.Json` 9.0.1 (past GHSA-5crp-9r3c-p9vr — masked in practice by `SIL.Core`'s own higher `Newtonsoft.Json` pin, same as above), and a legacy `System.Private.Uri` 4.3.0 dependency chain that only surfaced in runtime-identifier-specific restores (e.g. self-contained or single-file publishes) — vulnerable to CVE-2019-0981/[GHSA-5f2m-466j-3848](https://github.com/advisories/GHSA-5f2m-466j-3848) and CVE-2019-0980/[GHSA-xhfc-gr8f-ffwc](https://github.com/advisories/GHSA-xhfc-gr8f-ffwc) (both High) and CVE-2019-0657/[GHSA-x5qj-9vmx-7g6g](https://github.com/advisories/GHSA-x5qj-9vmx-7g6g) (Moderate).
- [SIL.Media, SIL.Media.Tests] Bump FFMpegCore from 5.0.0 to 5.5.0 to remove a vulnerable transitive `System.Text.Json` 7.0.1 dependency (High severity, [GHSA-hh2w-p6rv-4g7w](https://github.com/advisories/GHSA-hh2w-p6rv-4g7w)).
- [SIL.Core, SIL.Archiving, SIL.Archiving.Tests, SIL.DblBundle, SIL.DblBundle.Tests] Removed the `System.Net.Http`/`System.IO.Compression`/`System.IO.Compression.ZipFile` NuGet package references (see Removed, above). Beyond simply being obsolete netstandard1.x-era compatibility shims, in a runtime-identifier-specific restore (e.g. a self-contained or single-file publish) each of them pulled in the same legacy `System.Private.Uri` 4.3.0 chain described above for `icu.net`, independently of it.

## [17.0.0] - 2026-02-02

### Added

- [SIL.Core.Clearshare] Added new classes MetadataCore, CreativeCommonsLicenseInfo, and CustomLicenseInfo; these are Winforms-free base versions of the classes Metadata, CreativeCommonsLicense, and CustomLicense.
- [SIL.Core.Clearshare and SIL.Windows.Forms.Clearshare] Added LicenseUtils and LicenseWithImageUtils to handle the FromXmp method for creating a license. LicenseUtils constructs a bare license object that is Winforms-independent; LicenseWithImageUtils constructs a Winforms-dependent license object with access to license images.
- [SIL.Core.Clearshare] New methods "GetIsStringAvailableForLangId" and "GetDynamicStringOrEnglish" were added to Localizer for use in LicenseInfo's "GetBestLicenseTranslation" method, to remove LicenseInfo's L10NSharp dependency.
- [SIL.Windows.Forms.Clearshare] New ILicenseWithImage interface handles "GetImage" method for Winforms-dependent licenses, implemented in CreativeCommonsLicense and CustomLicense, and formerly included in LicenseInfo.
- [SIL.Core.Clearshare] New tests MetadataBareTests are based on previous MetadataTests in SIL.Windows.Forms.Clearshare. The tests were updated to use ImageSharp instead of Winforms for handling images.

### Fixed

- [SIL.DictionaryServices] Fix memory leak in LiftWriter
- [SIL.WritingSystems] Fix IetfLanguageTag.GetGeneralCode to handle cases when zh-CN or zh-TW is a prefix and not the whole string.
- [SIL.WritingSystems] More fixes to consistently use 繁体中文 and 简体中文 for Traditional and Simplified Chinese native language names, and Chinese (Traditional) and Chinese (Simplified) for their English names.
- [SIL.Windows.Forms] Prevent BetterLabel from responding to OnTextChanged when it has been disposed.
- [SIL.Windows.Forms] Prevent ContributorsListControl.GetContributionFromRow from throwing an exception when the DataGridView has no valid rows selected.

### Changed

- [SIL.Windows.Forms.i18n, SIL.Core.Desktop.i18n] BREAKING CHANGE: Move L10NSharpLocalizer from Windows.Forms to Core.Desktop so it can be accessed without Winforms dependency.
- [SIL.Windows.Forms.Clearshare] BREAKING CHANGE: Made LicenseInfo class independent of Windows Forms and moved it from SIL.Windows.Forms.Clearshare to SIL.Core.Clearshare.
	- The FromXmp method was moved to LicenseUtils and LicenseWithImageUtils to construct Winforms-independent and Winforms-dependent license types respectively.
	- The FromToken method was moved from LicenseInfo to LicenseWithLogo, so it can return the Winforms-dependent license types. FromToken is only used in libpalaso tests and examples, and a Winforms-independent version of this method is not needed.
	- The GetImage method from LicenseInfo was moved to the ILicenseWithImage interface, which is implemented by CreativeCommonsLicense and CustomLicense.
    - GetBestLicenseTranslation in LicenseInfo now uses Localizer instead of using L10NSharp.LocalizationManager.
- [SIL.Windows.Forms.Clearshare] Winforms-independent metadata and license functionality of Metadata, CreativeCommonsLicense, and CustomLicense were moved to new classes MetadataCore, CreativeCommonsLicenseInfo, and CustomLicenseInfo in SIL.Core.Clearshare. Metadata, CreativeCommonsLicense, and CustomLicense inherit from the Bare Winforms-free metadata and license versions.
- [SIL.Windows.Forms.Tests.Clearshare] Many tests from MetadataTests in SIL.Windows.Forms.Clearshare were moved to MetadataCoreTests in Core.Clearshare. Tests that use Winforms-specific versions of methods (e.g. Metadata.FromFile) were retained. Added checks to test that the correct (Winforms-dependent) License objects are created when loading from xmp, round tripping a license in a png, or saving metadata to tag.
- [SIL.Windows.Forms.Tests.Clearshare] LicenseInfoTests renamed LicenseWithLogoTests.
- [SIL.Windows.Forms] BREAKING CHANGE: Upgraded to L10nSharp v9. Any clients which also use L10nSharp must also upgrade to v9.
- [SIL.Windows.Forms] Add a reference to L10nSharp.Windows.Forms v9.
- [SIL.Windows.Forms.Keyboarding] BREAKING CHANGE: Upgraded to L10nSharp v9. Any clients which also use L10nSharp must also upgrade to v9.
- [SIL.Windows.Forms.Keyboarding] Add a reference to L10nSharp.Windows.Forms v9.
- [SIL.Windows.Forms] BREAKING CHANGE: ToolStripExtensions.InitializeWithAvailableUILocales() removed the ILocalizationManager parameter. This method no longer provides functionality to display the localization dialog box in response to the user clicking More.

### Removed

- [SIL.Windows.Forms] In .NET 8 builds, removed Scanner and Camera options from the Image Toolbox.

## [16.2.0] - 2025-09-24

### Added

- [SIL.libpalaso.l10ns] Added a number of languages to Crowdin that are used in Bloom, together with any translations that had been made in that project
- [SIL.libpalaso.l10ns] Add English xlf file to the package
- [SIL.TestUtilities] Added a Create method to TemporaryFolder that takes a TestContext
- [SIL.Media] Added .NET 8-Windows target (though it does not support AudioFactory.CreateAudioSession or anything that would require IrrKlang)
- [SIL.Core] Support for RobustFile.GetAccessControl in all builds

### Fixed

- [SIL.Windows.Forms] Made ContributorsListControl.GetCurrentContribution() return null in the case when a valid row is not selected.
- [SIL.WritingSystems] Make the English names for Chinese (Simplified) and Chinese (Traditional) consistent regardless of differences in Windows CultureInfo


## [16.1.0] - 2025-07-18

### Added

- [SIL.Windows.Forms] Added PortableClipboard.CanGetImage()
- [ClipboardTestApp] Restored this test program and added tests for PortableClipboard.CanGetImage() and GetImageFromClipboard()
- [SIL.Windows.Forms] Added SILAboutBox.Navigating and SILAboutBox.Navigated events to allow callers to customize how HTML links in the embedded browser are handled.
- [SIL.Windows.Forms] Added SILAboutBox.AllowExternalLinksToOpenInsideAboutBox property to control whether a `<base target="_blank" rel="noopener noreferrer">` line is automatically added to the HTML (if missing) to ensure links open in the system browser rather than within the About dialog box.
- [SIL.Core] Added static HtmlUtils class with methods for handling HTML to be displayed in browser controls (e.g., `SILAboutBox`), including support for fixing missing target attributes on links and copying simple asset files when creating a temp HTML file to display.

### Fixed

- [SIL.Windows.Forms] In `CustomDropDown.OnOpening`, fixed check that triggers timer to stop.
- [SIL.Windows.Forms] Fixed HtmlBrowserHandled.OnNewWindow to open external URLs (`target="_blank"`) in the system’s default browser instead of Internet Explorer. This improves behavior in SILAboutBox and other components that use the embedded browser.

### Changed

- [SIL.WritingSystems] Updated embedded langtags.json
- [SIL.WritingSystems] Updated embedded ianaSubtagRegistry.txt
- [SIL.Windows.Forms] Improved SILAboutBox to help prevent navigation issues when the supplied HTML contains links but lacks both a `<base target="_blank">` element and explicit `target="_blank"` attributes on the links. If the Navigating event is not handled, such links would otherwise open within the About box itself, often resulting in unexpected behavior. A sensible fallback is now applied automatically to the HTML, and in debug mode, a developer warning is shown.
- [SIL.Windows.Forms] Documented previously undocumented feature: SILAboutBox constructor can accept either a filename or a file URI.


## [16.0.0] - 2025-05-20

### Added

- [SIL.WritingSystems] Added public DownloadLanguageTags method for updating the cached langtags.json from the SLDR repository.
- [SIL.Core] Add environment variable to disable `GlobalMutex` across processes. Helpful for snap packages in Linux.
- [SIL.Core] Added string extension method SplitLines.
- [SIL.Windows.Forms] Added ContributorsListControl.Initialize method to allow the model to be set later when using the (existing) parameterless constructor in Designer.
- [SIL.Windows.Forms] In class SettingsLauncherButton, added property Link to expose the link label. This enables changing its color, font, etc.
- [SIL.Windows.Forms.Scripture] Added VerseControl.TabKeyPressedInVerseField event to VerseControl to support tabbing out of the verse field of a VerseControl into the next control in the tab order rather than cycling back to the book field.
- [SIL.Windows.Forms] Added OtherKeysToTreatAsInputKeys property to EnterTextBox.
- [SIL.DictionaryServices] Added Fields property to LexEntry. Modified LiftWriter.Add(LexEntry entry) to also write the content of entry.Fields.
- [SIL.Windows.Forms] Added correctly spelled HeaderLabel.ShowWindowBackgroundOnTopAndRightEdge.
- [SIL.Core] Added correctly spelled XmlUtils.ConvertMultiParagraphToSafeXml.
- [SIL.Core] Added DateTimeExtensions.ParseModernPastDateTimePermissivelyWithException (as the most probable replacement for the deprecated version of ParseDateTimePermissivelyWithException).
- [SIL.Core] Added DateTimeExtensions.ParsePastDateTimePermissivelyWithException as a convenience method.
- [SIL.Core] Added overload of DateTimeExtensions.ParseDateTimePermissivelyWithException that takes parameters `reasonableMin` and `reasonableMax`.

### Fixed

- [SIL.Windows.Forms] Changed build date in SILAboutBox to be computed using the last write time instead of creation time.
- [SIL.Windows.Forms] Made FadingMessageWindow implement all UI logic on the main UI thread in a thread-safe way. Fixes crashes like SP-2340.
- [SIL.Windows.Forms] Made ContributorsListControl more threadsafe. Possibly fixes crashes like SP-2353 or at least makes them less likely.
- [SIL.WritingSystems] Added check to Subtag.Equals to ensure two subtags being compared are of same derived type. This could potentially be a subtle breaking change in the unlikely event that someone was intentionally relying on the previous errant behavior.
- [SIL.Windows.Forms] Fix loss of precision in Animator.FrameRate getter.
- [SIL.Core] Changed ReplaceSubstringInAttr.Visit to use StringComparison.Ordinal rather than the default (StringComparison.CurrentCulture), and also made it correctly return true when the replacement was made successfully. Although either of these could potentially be a BREAKING CHANGE, in practice, it seems unlikely that anyone would have been relying on CurrentCulture comparisons, and although the return value is used, it seems to be used merely to set a flag that is returned from the callers, and the callers I could find for those methods all appear to ignore the returned value. In any case, if someone were relying on the return value, it's unlikely they could have found it helpful to have it return false unconditionally.

### Changed

- [SIL.TestUtilities] Made FluentAssertXml classes use "Assert.That" so they can work in clients that use NUnit 4.
- [SIL.Windows.Forms] Removed protected members from FadingMessageWindow: MsgThread, MsgForm, Text, MsgPoint, and ShowForm. (The underlying implementation needed to be changed, and the existing implementation was such that these members would be unlikely to have been meaningful or helpful in a derived class anyway.)
- [SIL.Windows.Forms] Added the stated requirement that FadingMessageWindow.Show be called on the UI thread.
- [SIL.WritingSystems] Changed optional parameter of SLDR's Initialize from offlineMode to offlineTestMode (technically a breaking change).
- [SIL.WritingSystems] Added optional parameter to InitializeLanguageTags: bool downloadLanguageTags (default true).
- [SIL.WritingSystems] Download of langtags.json handled with ETag and If-None-Match headers instead of If-Modified-Since.
- [SIL.WritingSystems] Added version number to the UserAgent string used for LDML and langtags.json requests.
- [SIL.DictionaryServices] In class LiftLexEntryRepository, renamed private method GetTrimmedElementsSeperatedBySemiColon to GetTrimmedElementsSeparatedBySemiColon and private method CheckIfTokenHasAlreadyBeenReturnedForThisSemanticDomain parameter fieldsandValuesForRecordTokens to fieldsAndValuesForRecordTokens.
- [SIL.DictionaryServices.Tests] Renamed test class LiftLexEntryRepositoryStateUnitializedTests to LiftLexEntryRepositoryStateUninitializedTests.
- [SIL.DictionaryServices.Tests.Lift] Renamed test class LiftRepositoryStateUnitializedTests to LiftRepositoryStateUninitializedTests.
- [SIL.Tests.Data] Renamed test interface IRepositoryStateUnitializedTests to IRepositoryStateUninitializedTests and test class MemoryRepositoryStateUnitializedTests to MemoryRepositoryStateUninitializedTests.
- [SIL.Tests.Spelling] Renamed test class SpellingwordTokenizerTests to SpellingWordTokenizerTests.
- [SIL.Tests.Text] In test class MultiTextBaseTests, renamed method AnnotationOfMisssingAlternative to AnnotationOfMissingAlternative.
- [SIL.Windows.Forms.Keyboarding.Tests] In test class XkbKeyboardAdapterTests, renamed method Errorkeyboards to ErrorKeyboards.
- [SIL.Windows.Forms.Keyboarding.Windows] In internal interface ITfInputProcessorProfileMgr, renamed method RegisterProfile parameter hklsubstitute to hklSubstitute.
- [SIL.Windows.Forms.Reporting] In class ProblemNotificationDialog, renamed internal property \_reoccurenceMessage to \_reoccurrenceMessage.
- [SIL.Windows.Forms.Widgets] Fix loss of precision in drawing arrows within HorizontalSpinner.OnPaint.
- [SIL.WritingSystems] In class LanguageLookup changed private method AddLanguage parameter threelettercode to threeLetterCode.
- [SIL.WritingSystems] Updated langtags.json and ianaSubtagRegistry.txt in Resources.
- [SIL.Xml] BREAKING CHANGE: In class XmlUtils, renamed method GetIndendentedXml to GetIndentedXml.
- [SIL.UsbDrive.Linux] BREAKING CHANGE: In interface IUDiskDevice renamed method DriveAtaSmartInitiateSelftest to DriveAtaSmartInitiateSelfTest and property DevicePresentationNopolicy to DevicePresentationNoPolicy.
- [SIL.DictionaryServices.Model] BREAKING CHANGE: In class LexEntry, renamed WellKnownProperties.FlagSkipBaseform to WellKnownProperties.FlagSkipBaseForm and GetSomeMeaningToUseInAbsenseOfHeadWord to GetSomeMeaningToUseInAbsenceOfHeadWord.
- [SIL.DictionaryServices.Model] BREAKING CHANGE: In classes LexEntry and LexSense, renamed method CleanUpAfterEditting to CleanUpAfterEditing.
- [SIL.Lift] BREAKING CHANGE: In abstract class PalasoDataObject, renamed method CleanUpAfterEditting to CleanUpAfterEditing.
- [SIL.Reporting] BREAKING CHANGE: In classes ErrorReport and ExceptionHelper, renamed methed GetHiearchicalExceptionInfo to GetHierarchicalExceptionInfo.
- [SIL.Reporting] BREAKING CHANGE: In interface IRepeatNoticePolicy and classes ShowAlwaysPolicy and ShowOncePerSessionBasedOnExactMessagePolicy, renamed property ReoccurenceMessage to ReoccurrenceMessage.
- [SIL.Reporting] BREAKING CHANGE: In class FontAnalytics, renamed property MinumumInterval to MinimumInterval.
- [SIL.Scripture] BREAKING CHANGE: In class BCVRef method MakeReferenceString, renamed parameter supressChapterForIntroMatter to suppressChapterForIntroMatter.
- [SIL.Windows.Forms.ImageToolbox] BREAKING CHANGE: Changed class PalsoImageNotDisposed to PalasoImageNotDisposed.
- [SIL.Windows.Forms.Reporting] BREAKING CHANGE: In class ProblemNotificationDialog, renamed method ReoccurenceMessage to ReoccurrenceMessage.
- [SIL.WritingSystems] BREAKING CHANGE: A new FontDefinition now has .Role default to FontRoles.None rather than FontRoles.Default. Likewise, the method LdmlDataMapper.Read now reads in a font with no type as FontRoles.None instead of FontRoles.Default.
- [SIL.WritingSystems] Added UI to enum FontRoles; the methods LdmlDataMapper.Read and LdmlDataMapper.Write now support fonts with type "ui". Also, if the ldml file has a font type not covered in FontRoles, LdmlDataMapper.Read will add it as FontRoles.Default.
- [SIL.Windows.Forms] BREAKING CHANGE: Upgraded dependency on L10nSharp. See note regarding creating LocalizationManager before calling localization methods. In tests, it may be expedient to set `LocalizationManager.StrictInitializationMode` to false.
- [SIL.Windows.Forms.Keyboarding] BREAKING CHANGE: Upgraded dependency on L10nSharp. See note regarding creating LocalizationManager before calling localization methods. In tests, it may be expedient to set `LocalizationManager.StrictInitializationMode` to false.
- [SIL.Core] Improved efficiency in XmlUtils methods: MakeSafeXml and ConvertMultiParagraphToSafeXml (name corrected), and MakeSafeXmlAttribute.
- [SIL.Core] BREAKING CHANGE (potentially): Made ParseDateTimePermissivelyWithException into an extension method (on string).
- [SIL.Core] BREAKING CHANGE (potentially): Changed behavior of DateTimeExtensions.ParseDateTimePermissivelyWithException (now deprecated) to try to interpret the date according to either the Gregorian calendar or the Buddhist calender in order to get the date to fall within a reasonable expected range (from 1/1/1900 through one day in the future). This means that depending on the current culture, dates might be interpreted differently from before. The known places in SIL code where this method is used seems to be for dates in the recent past (modern times); hence the default range. A new overload was added that will allow callers with other needs to specify a different range.
- [SIL.Windows.Forms] BREAKING CHANGE: ImageToolbox Removed support for Linux due to no longer using DialogAdapters. Affects `OpenFileDialogWithViews`
- [SIL.Windows.Forms.Keyboarding] BREAKING CHANGE: Moved Keyman legacy libraries to Nuget to fix runtime errors in modern .NET builds.

### Deprecated

- [SIL.DictionaryServices] Deprecated the second parameter of GetHumanReadableIdWithAnyIllegalUnicodeEscaped: Added GetHumanReadableIdWithAnyIllegalUnicodeEscaped(LexEntry entry) and marked GetHumanReadableIdWithAnyIllegalUnicodeEscaped(LexEntry entry, Dictionary<string, int> idsAndCounts) as [Obsolete].
- [SIL.Windows.Forms] Marked the misspelled HeaderLabel.ShowWindowBackgroudOnTopAndRightEdge as [Obsolete] in favor of correctly spelled ShowWindowBackgroundOnTopAndRightEdge.
- [SIL.Core] Marked the misspelled XmlUtils.ConvertMultiparagraphToSafeXml as [Obsolete] in favor of correctly spelled ConvertMultiParagraphToSafeXml.
- [SIL.Core] Marked GetAttributeValue as deprecated in favor of GetOptionalAttributeValue. (According to the summary, this has been deprecated for a long time, but it was not officially marked as obsolete.)
- [SIL.Core] Marked DateTimeExtensions.ParseDateTimePermissivelyWithException as [Obsolete] in favor of ParseModernPastDateTimePermissivelyWithException (or ParsePastDateTimePermissivelyWithException or the new overload of ParseDateTimePermissivelyWithException).


## [15.0.0] - 2025-01-06

### Added

- [SIL.Core] Added optional parameter, preserveNamespaces, to XmlUtils.WriteNode
- [SIL.Core] Added optional parameter, includeSystemLibraries, to AcknowledgementsProvider.CollectAcknowledgements
- [SIL.Windows.Forms] Added ability to select which SIL logo(s) to use in SILAboutBox.
- [SIL.Windows.Forms] Added public enum Widgets.SilLogoVariant
- [SIL.Windows.Forms] Added to Widgets.SilResources: AllLogoVariants, GetLogo, and SilLogoRandom (to replace SilLogo101x113)
- [SIL.Core] Added macOS support for `GlobalMutex`
- [SIL.Archiving] Added ArchivingDlgViewModel.Standard and ArchivingDlgViewModel.StringId enumerations.
- [SIL.Archiving] Added public delegate ArchivingDlgViewModel.ExceptionHandler and event ArchivingDlgViewModel.OnExceptionDuringLaunch.
- [SIL.Archiving] Added IArchivingProgressDisplay interface.
- [SIL.Archiving] Added overload of ArchivingDlgViewModel.DisplayMessage to take format parameters.
- [SIL.Archiving] Added public overload of ArchivingDlgViewModel.LaunchArchivingProgram.
- [SIL.Archiving] Added protected methods to ArchivingDlgViewModel: ReportMajorProgressPoint, ReportProgress, CleanUp
- [SIL.Windows.Forms.Archiving] Added protected virtual properties ArchiveTypeForTitleBar and InformativeText to ArchivingDlg.
- [SIL.Windows.Forms.Archiving] Added public virtual method GetMessage to ArchivingDlg.
- [SIL.Windows.Forms.Archiving] Added public virtual property ArchiveTypeName to ArchivingDlg.
- [SIL.Windows.Forms.Archiving] Added protected methods DisplayMessage and Initialize (async) to ArchivingDlg.
- [SIL.Windows.Forms.Archiving] Added protected virtual method PackageCreationComplete to ArchivingDlg.
- [SIL.Windows.Forms.Archiving] Added (public) override of property ArchiveTypeName to IMDIArchivingDlg.
- [SIL.Windows.Forms.Archiving] Added (protected) override of property InformativeText to IMDIArchivingDlg.
- [SIL.Windows.Forms.Archiving] Added (protected) override of method PackageCreationComplete to IMDIArchivingDlg.
- [SIL.Windows.Forms.Archiving] Added (public) override of method GetMessage to IMDIArchivingDlg.
- [SIL.Windows.Forms.Archiving] Added public extensions class LinkLabelExtensions with some methods that were formerly in Extensions class (now in SIL.Archiving).
- [SIL.Archiving] Added public property isValid to IMDIPackage.
- [SIL.Archiving] Added public event InitializationFailed to IMDIArchivingDlgViewModel.
- [SIL.Archiving] Added the following properties to ArchivingDlgViewModel as an alternative way to customize the initial summary displayed: GetOverriddenPreArchivingMessages, InitialFileGroupDisplayMessageType, OverrideGetFileGroupDisplayMessage
- [SIL.Media] Added FFmpegRunner.MinimumVersion property (also used by MediaInfo for FFprobe).
- [SIL.Windows.Forms.WritingSystems] Added Caption property to LanguageLookupDialog.

### Fixed

- [SIL.Archiving] Fixed typo in RampArchivingDlgViewModel for Ethnomusicology performance collection.
- [SIL.Archiving] Changed URLs that used http: to https: in resource EmptyMets.xml.
- [SIL.Core.Desktop] Implemented GetDefaultProgramForFileType (as trenamed) in a way that works on Windows 11, Mono (probably) and MacOS (untested).
- [SIL.Media] MediaInfo.HaveNecessaryComponents properly returns true if FFprobe is on the system path.
- [SIL.Media] Made MediaInfo.FFprobeFolder look for and return the folder when first accessed, even if no prior call to the setter or other action had caused it t be found.
- [SIL.Core] Made GetSafeDirectories not crash and simply not return any subdirectory the user does not have permission to access.
- [SIL.Core] In GetDirectoryDistributedWithApplication, prevented a failure in accessing one of the specified subfolders from allowing it to try the others.
- [SIL.Window.Forms] When choosing a file in the ImageToolbox.AcquireImageControl, a FileOk handler is simulated that verifies the selected file passes the given filter. Users can defeat the filter mechanism by pasting or typing the file name. While the returned filename does not pass the filter, the dialog is reopened until the user either chooses a proper filename or cancels the dialog. The native FileOk handler can prevent the dialog from closing: we can't achieve that. (See BL-13552.)

### Changed

- BREAKING CHANGE: Replaced dependency on DotNetZip with System.IO.Compression.ZipFile (Client installers will need to be changed.)
- BREAKING CHANGE: Changed to target .Net Framework 4.6.2 instead of 4.6.1
- [SIL.Windows.Forms] Look for PNG data on clipboard before checking for plain image in WindowsClipboard.GetImageFromClipboard() in order to preserve transparency in copied images.
- [SIL.Windows.Forms] Changed layout of SILAboutBox to accommodate wider SIL logo.
- [SIL.Windows.Forms.Archiving] Split SIL.Archiving, moving Winforms portions (including dependency on L10nSharp) to SIL.Windows.Forms.Archiving.
- [SIL.Archiving] Changed IMDIArchivingDlgViewModel.ArchivingPackage to return an IMDIPackage (instead of an IArchivingPackage).
- [SIL.Archiving] Required ArchivingDlgViewModel implementations to implement IDisposable.
- [SIL.Archiving] Made protected members in ArchivingDlgViewModel private, adding protected accessors as needed.
- [SIL.Archiving] In ArchivingDlgViewModel, renamed DisplayMessageEventHandler to MessageEventHandler, OnDisplayMessage to OnReportMessage, DisplayErrorEventHandler to ErrorEventHandler, and OnDisplayError to OnError.
- [SIL.Archiving] Changed signature of ArchivingDlgViewModel.OverrideDisplayInitialSummary to include a CancellationToken.
- [SIL.Archiving] Made ArchivingDlgViewModel.ArchiveType property public and changed it from a string to Standard (new enum).
- [SIL.Archiving] Changed signature of setFilesToArchive delegate in ArchivingDlgViewModel's protected constructor.
- [SIL.Archiving] Changed return type of ArchivingDlgViewModel.Initialize (to make it async) and added two parameters.
- [SIL.Archiving] Changed the signature of protected methods in ArchivingDlgViewModel: LaunchArchivingProgram, GetFileExcludedMsg.
- [SIL.Archiving] Changed the signature of the public method ArchivingDlgViewModel.CreatePackage.
- [SIL.Archiving] Changed underlying type of public enums VernacularMaterialsType and SilDomain from ulong to long.
- [SIL.Archiving] Replaced protected \_keys field (now private) in abstract class ArchivingPackage with protected accessor property Keys.
- [SIL.Archiving] IMDIArchivingDlgViewModel (subclass of ArchivingDlgViewModel) affected by many of the changes to the base class.
- [SIL.Archiving] IMDIArchivingDlgViewModel and RampArchivingDlgViewModel (subclasses of ArchivingDlgViewModel) affected by many of the changes to the base class.
- [SIL.Archiving] IMDIArchivingDlgViewModel constructor signature changed.
- [SIL.Archiving] RampArchivingDlgViewModel constructor signature changed.
- [SIL.Windows.Forms.Archiving] Made ArchivingDlg implement IArchivingProgressDisplay.
- [SIL.Windows.Forms.Archiving] ArchivingDlg constructor signature changed: removed localizationManagerId; added optional archiveInfoHyperlinkText; made some other parameters optional.
- [SIL.Windows.Forms.Archiving] IMDIArchivingDlg constructor signature changed: added appSpecificArchivalProcessInfo.
- [SIL.Windows.Forms] Split ClearShare code, moving non-Winforms portions to SIL.Core (SIL.Core.ClearShare namespace)
- [SIL.Core] Added optional parameter to OlacSystem.GetRoles to allow caller to provide its own XML with role definitions.
- [SIL.Windows.Forms] Split License into a base class called License and a derived LicenseWithLogo, so that License could be in SIL.Core.
- [SIL.Archiving] Changed IArchivingSession.Files (and Session.Files) into an IReadonlyList.
- [SIL.Archiving] Made IMDIPackage.CreateIMDIPackage asynchronous, changing its signature to take a CancellationToken parameter and return Task<bool>.
- [SIL.Archiving] Made MetaTranscript.WriteCorpusImdiFile asynchronous, changing its signature to return Task<bool>.
- [SIL.Archiving] Changed the name of the third parameter in ArchivingDlgViewModel.AddFileGroup from progressMessage to addingToArchiveProgressMessage.
- [SIL.Windows.Forms.Archiving] Changed Cancel Button to say Close instead in IMDIArchivingDlg.
- [SIL.Core.Desktop] Renamed GetFromRegistryProgramThatOpensFileType to GetDefaultProgramForFileType.
- [SIL.Media] Made FFmpegRunner able to use version of FFmpeg found on the path.
- [SIL.Media] Upgraded irrKlang to v. 1.6.
- [SIL.Media] In FFmpegRunner, changed ExtractMp3Audio, ExtractOggAudio, ExtractAudio, and ChangeNumberOfAudioChannels to use LocateAndRememberFFmpeg instead of LocateFFmpeg. This is potentially a breaking change but only in the edge case where an app does not install FFmpeg and the user installs it while running the app.
- [SIL.Media] Made the Windows implementation of ISimpleAudioSession more robust in that it will attempt to create an irrKlang-based recorder even if there is no audio output device enabled.
- [SIL.Media] Made FFmpegRunner explicitly a static class (technically a breaking change, though all methods were already static).
- [SIL.Media] Made FFmpegRunner look for the exe on the path before trying to find a version installed for Audacity (which is unlikely to succeed anyway).
- [SIL.Media] Made MediaInfo look for the FFprobe exe in the same location as FFmpeg when the application has specified the location for it or when it was previously located in one of the expected locations. Also made it more robust by making it more likely to find FFprobe (when it is on the system path).

### Removed

- Support for .Net Framework 4.6.1
- [SIL.Windows.Forms] Removed SilLogo101x113 from Widgets.SilResources. Use SilLogoRandom or specify desired variant instead.
- [SIL.Windows.Forms] Removed previously deprecated CreativeCommonsLicense.IntergovernmentalOriganizationQualifier
- [SIL.Archiving] Removed abstract properties from ArchivingDlgViewModel: InformativeText and ArchiveInfoHyperlinkText.
- [SIL.Archiving] Removed public method ArchivingDlgViewModel.Cancel. (Now handled via cancellation tokens.)
- [SIL.Archiving] Removed protected methods from ArchivingDlgViewModel: PreparingFilesMsg, GetSavingFilesMsg
- [SIL.Archiving] Removed protected fields (renamed and made private) from ArchivingLanguage: \_iso3Code, \_englishName
- [SIL.Archiving] Removed protected fields (made private) from ArchivingFile: \_fullName, \_fileName, \_fileSize, \_mimeType, \_descriptions, \_accessProtocol
- [SIL.Archiving] Removed public methods CreateMetsFile and CreateRampPackage from RampArchivingDlgViewModel (made internal).
- [SIL.Archiving] Removed ArchivingPackage and AddSession from ArchivingDlgViewModel and RampArchivingDlgViewModel (where they threw NotImplementedExceptions)


## [14.1.1] - 2024-05-23

### Fixed

- [SIL.Windows.Forms.DblBundle] Fixed bug in ProjectsListBase that made it impossible to select a project after double-clicking a column header. (See HT-475)


## [14.1.0] - 2024-05-13

### Added

- [SIL.Windows.Forms] Added static SilResources class with property SilLogo101x113.

### Fixed

- [SIL.Windows.Forms] Fixed backwards logic for LocalizationIncompleteViewModel.ShouldShowDialog (Technically this is a breaking contractual change, since effectively the behavior is the opposite of the original implementation, but the name so clearly indicates the desired behavior that it seems unlikely any subclass implementation would have implemented the logic according to the previously expected backwards behavior.)


## [14.0.0] - 2024-04-09

### Changed

- [SIL.Archiving] Upgraded to L10nSharp 7.0.0
- [SIL.Windows.Forms] Upgraded to L10nSharp 7.0.0
- [SIL.Windows.Forms.DblBundle] Upgraded to L10nSharp 7.0.0
- [SIL.Windows.Forms.Keyboarding] Upgraded to L10nSharp 7.0.0
- [SIL.Windows.Forms.WritingSystems] Upgraded to L10nSharp 7.0.0
- [SIL.Core] `RaiseExceptionIfFailed` no longer throws an exception if user cancelled


## [13.0.1] - 2024-01-09

### Fixed

- [SIL.Core] Fixed bug in extension method GetLongestUsefulCommonSubstring when string ends with an Object replacement character
- [SIL.Core] LogBox: Checked for disposed log box or caller-requested cancel in SafeInvoke so we don't try to write messages or scroll.


## [13.0.0] - 2023-12-07

### Added

- [SIL.Core] `RobustFile.Open`, `RobustFile.AppendAllText`, `RobustFile.WriteAllLines`, `RobustFile.GetAccessControl`, `RobustIO.EnumerateFilesInDirectory`, `RobustIO.EnumerateDirectoriesInDirectory`, `RobustIO.EnumerateEntriesInDirectory`, `RobustIO.RequireThatDirectoryExists`, `RobustIO.GetFileStream`, `RobustIO.ReadAllTextFromFileWhichMightGetWrittenTo`, and `RobustIO.IsFileLocked` methods
- [SIL.Core.Desktop] `RobustImageIO.GetImageFromFile` method
- [SIL.Windows.Forms] `ImageToolboxControl.ImageChanged` (selected or cropped) and `ImageToolboxControl.MetadataChanged` events
- [SIL.Windows.Forms] Text box to edit `AttributionUrl` in `MetadataEditorControl`
- [SIL.Windows.Forms] Interop.WIA.dll for MSIL (doesn't seem to work with 32-bit apps, so the existing dll remains unchanged)
- [SIL.Scripture] Made static methods TryGetVerseNum, ParseVerseNumberRange, and ParseVerseNumber public
- [SIL.Core] `CanWriteToDirectories` and `CanWriteToDirectory`
- [SIL.Windows.Forms] `CanWriteToDirectories`, `CanWriteToDirectory` and `ReportDefenderProblem`
- [SIL.Core] `StrLengthComparer`, IEnumerable<T>.ToString extension methods, IList<T>.ContainsSequence<T> extension method
- [SIL.Windows.Forms] `ConfirmFileOverwriteDlg`
- [SIL.Windows.Forms] several constructors and `Restore` method to `WaitCursor`
- [SIL.Media.NAudio] added an overload to `BeginMonitoring` with `catchAndReportExceptions` parameter

### Fixed

- [SIL.Windows.Forms.ClearShare] Fixed Metadata.LoadProperties to catch the ArgumentOutOfRangeException thrown by TagLib.File.Create when unknown data is found in the IPTC profile segment. The rest of the metadata (Exif / XMP) is likely to be okay, but won't be available until TagLib is fixed to allow this. Not having the metadata available shouldn't prevent using the image. Note that clients can now read the exception caught while loading if so desired.
- [SIL.Windows.Forms.WritingSystem.WSIdentifiers] Changed ComboBox controls in WSIdentifierView and ScriptRegionVariantView to DropDownList style to prevent accidental editing that shouldn't happen
- [SIL.Windows.Forms.ClearShare] Make Metadata.Write (and a few other methods) more robust
- [SIL.Core.Desktop] Make FileUtils.ReplaceFileWithUserInteractionIfNeeded robust
- [SIL.Core] Make RobustFile.ReplaceByCopyDelete truly robust
- [SIL.Core] Make RetryUtility retry for exceptions that are subclasses of the ones listed to try. For example, by default (IOException) it will now retry for FileNotFoundException.
- [SIL.Windows.Forms] Spelling of `CreativeCommonsLicense.IntergovernmentalOrganizationQualifier`
- [SIL.Windows.Forms] Fixed internationalization problem: SettingsProtection.LauncherButtonLabel was used as ID for two different strings.
- [SIL.Windows.Forms] Fix 4 img metadata methods that could fail due to cloud or scanning interference
- [SIL.Windows.Forms] Fixed error in BetterGrid.OnCellContentClick to make it so the delete button works correctly if there is no "new row."

### Changed

- [SIL.DictionaryServices] Renamed parameter of LiftWriter.WriteHeader from headerConentsNotIncludingHeaderElement to headerContentsNotIncludingHeaderElement
- [SIL.WritingSystems] Updated langtags.json and ianaSubtagRegistry.txt
- [SIL.Core] Enhanced ErrorReport.GetOperatingSystemLabel method to report Windows 11+ and list the version as well.
- [SIL.Core] Enhanced RetryUtility.Retry methods to optionally improve debugging messages, and fixed existing RobustFile and RobustIO methods to use the new optional debugging parameter
- [SIL.Media] Changed the FrameRate reported in VideoInfo from FrameRate to AvgFrameRate.
- [SIL.Windows.Forms] Fixed spelling error in ImageGalleryControl, renaming SetIntialSearchTerm to SetInitialSearchTerm.
- [SIL.Windows.Forms] Made `WaitCursor` class (which used to contain only static methods) implement IDisposable

### Removed

- [SIL.Windows.Forms] ImageGalleryControl.InSomeoneElesesDesignMode (seemingly unused and misspelled)
- [SIL.Windows.Forms] Checkbox for `IntergovernmentalOrganizationQualifier` from `MetadataEditorControl`


## [12.0.1] - 2023-05-26

### Fixed

- [SIL.Windows.Forms] Make `PalasoImage.FromFile(Robustly)` methods more robust
- [SIL.Windows.Forms] Update dll to `libdl.so.2` to make compatible with Ubuntu 22.x. Affects multiple projects.
- [SIL.Core] Fixed `BulkObservableList.MoveRange` method when moving a single item forward.


## [12.0.0] - 2023-02-14

### Added

- [SIL.Core.Desktop] Added aiff, m4a, voc, and amr formats to AudioFileExtensions
- [SIL.Core.Desktop] Added webm and mkv formats to VideoFileExtensions
- [SIL.Media] MediaInfo.AnalysisData property
- [SIL.Media] MediaInfo.FFprobeFolder

### Changed

- [SIL.Core.Desktop] Fixed typo in list of AudioFileExtensions: "acc" changed to "aac"
- [SIL.Media] FFmpegRunner will now also look for and use a version of FFmpeg installed using chocolatey
- [SIL.Media] MediaInfo now used FFprobe instead of FFmpeg to get media information. Depends on FFMpegCore library.

### Removed

- [SIL.Media] MediaInfo.RawData property (replaced by AnalysisData)


## [11.0.1] - 2023-01-27

### Fixed

- [SIL.Windows.Forms] Prevent changing row in ContributorsListControl if the row is dirty and is not in a valid state to commit edit (SP-2297)


## [11.0.0] - 2023-01-19

### Added

- [SIL.Core] Added `SIL.Reporting.FontAnalytics` class.
- [SIL.Core] Added `ObjectModel.ObservableISet` as a parent class to the existing `ObservableHashSet`
- [SIL.Core] Added `ObjectModel.ObservableSortedSet` (child class of `ObservableISet`)
- [SIL.DblBundle] Added const strings to UsxNode for the various USX element names.
- [SIL.DblBundle] Added protected method GetAttribute to UsxNode.
- [SIL.DblBundle] Added sealed subclasses of UsxNode: UsxPara and UsxChar.
- [SIL.DblBundle] Added property IsChapterStart to UsxChapter.
- [SIL.Reporting] Added TypeOfExistingHandler property to ExceptionHandler.

### Fixed

- [SIL.DblBundle] Attempting to construct a UsxNode based on an invalid XmlNode now throws an exception in the constructor in most cases rather than later when properties are accessed.
- [SIL.DblBundle] Accessing UsxChapter.ChapterNumber on a chapter end node returns the chapter number (from the eid attribute) instead of throwing an exception.
- [SIL.WritingSystems] Prevent (and clean up) duplicate URLs in LDML files for Fonts, Keyboards, and Spell Check Dictionaries.
- [SIL.Archiving] Set UseZip64WhenSaving to Zip64Option.AsNecessary to prevent crash with large archives

### Changed

- [SIL.Archiving] Changed REAP access protocol label from "Insite users" to "REAP users"
- [SIL.Archiving] Fixed typo in name of ArchiveAccessProtocol.GetDocumentationUri methods
- [SIL.Archiving] Changed ArchiveAccessProtocol.GetDocumentationUri methods
- [SIL.Archiving] Changed ArchiveAccessProtocol.SetChoicesFromCsv to throw ArgumentNullException instead of NullReferenceException. Also made it discard duplicate choices if the list contains duplicates.
- [SIL.Core] `FileLocationUtilities.GetDirectoryDistributedWithApplication` checks not only in
  `DistFiles`, `common`, and `src` subdirectories, but also directly in the application or solution directory.
- [SIL.Core] Store URLs in Sets instead of Lists in `IKeyboardDefinition` (to prevent duplicates)
- [SIL.DblBundle.Tests] Made GetChaptersAndParasForMarkOneContaining2Verses private.
- [SIL.DblBundle] Made UsxNode abstract.
- [SIL.DblBundle] Made UsxNode.StyleTag virtual. Calling UsxChapter.StyleTag on a chapter end node returns null instead of throwing an exception.
- [SIL.DblBundle] Made UsxChapter sealed.
- [SIL.Core] Store URLs in Sets instead of Lists in `FontDefinition` and `SpellCheckDictionaryDefinition` (to prevent duplicates)
- [SIL.Windows.Forms] Upgraded to L10nSharp 6.0.0
- [SIL.Windows.Forms.DblBundle] Upgraded to L10nSharp 6.0.0
- [SIL.Windows.Forms.WritingSystems] Upgraded to L10nSharp 6.0.0

### Removed

- [SIL.Core.Desktop] Removed deprecated properties and methods from `FileLocator`:
  `DirectoryOfApplicationOrSolution`, `DirectoryOfTheApplicationExecutable`, `LocateExecutable`,
  `GetFileDistributedWithApplication`, `GetDirectoryDistributedWithApplication`,
  and `LocateInProgramFiles`.
- [SIL.Core.Desktop] Removed deprecated methods from `DirectoryUtilities`:
  `CopyDirectoryWithException`, `AreDirectoriesEquivalent`, `MoveDirectorySafely`,
  `GetSafeDirectories`, `DeleteDirectoryRobust`, `GetUniqueFolderPath`. and `DirectoryIsEmpty`.
- [SIL.Core.Desktop] Removed deprecated methods from `FileUtils`: `IsFileLocked`,
  `GrepFile`, `CheckValidPathname`, `ReplaceByCopyDelete`, `MakePathSafeFromEncodingProblems`,
  `NormalizePath`, and `StripFilePrefix`.
- [SIL.Core] Removed deprecated class `CoreSetup`.
- [SIL.Core] Removed deprecated method `CreateResultsWithNoDuplicates` from `ResultSet`.
- [SIL.Core] Removed deprecated extension method `IEnumerable<T>.Concat<T>(string)`.
- [SIL.Core] Removed deprecated methods from `PathUtilities`: `GetDeviceNumber`,
  `PathsAreOnSameVolume`, `PathContainsDirectory`.
- [SIL.Core] Removed deprecated class `HttpUtilityFromMono`.
- [SIL.Core] Removed deprecated parameterless `Init` method from `ExceptionHandler`.
- [SIL.Core] Removed deprecated `Init` method from `UsageReporter` (the one without
  the `reportAsDeveloper` parameter).
- [SIL.Core] Removed deprecated methods from `XmlUtils`: `GetAttributeValue`,
  `GetManditoryAttributeValue`, and `AppendAttribute`.
- [SIL.DblBundle] Removed deprecated methods from `TextBundle`: `CopyVersificationFile`,
  `CopyFontFiles`, and `CopyLdmlFile`.
- [SIL.DictionaryServices.Tests] Removed deprecated `AssertEqualsCanonicalString`
  method from `LiftWriterTests`.
- [SIL.Media] Removed deprecated `AudioSession` method from `AudioFactory`.
- [SIL.TestUtilities] Removed deprecated c'tor, properties and methods from
  `TemporaryFolder`: `TemporaryFolder()`, `FolderPath`, `Delete`, and `GetTemporaryFile`.
- [SIL.Windows.Forms] Removed deprecated `GetSummaryParagraph(string)` method from
  `MetaData`.
- [SIL.Windows.Forms] Removed deprecated `UseComboButtonStyle` from PushButtonColumn`.


## [10.1.0] - 2022-08-26

### Added

- [SIL.Core] Added SIL.PlatformUtilities.Platform.IsFlatpak property.
- [SIL.Core.Desktop] Added Testing channel to UpdateSettings.

### Fixed

- [SIL.Archiving] Fixed formatting of DateTimes
- [SIL.Core] Fixed SIL.IO.PathUtilities.DeleteToRecycleBin and .GetDefaultFileManager to work in a flatpak environment.
- [SIL.Lexicon] Fixed crash caused by incorrect processing of keyboard data
- [SIL.Scripture] Fixed SIL.Scripture.MultilingScrBooks.VerseRefRegex to make punctuation more specific
- [SIL.Windows.Forms] Fixed ImageToolbox.ImageGallery.ImageCollectionManager.FromStandardLocations to work in a flatpak environment.
- [SIL.WritingSystems] Fixed SLDR initialization for users with European number formats.


## [10.0.0] - 2022-08-04

### Added

- [SIL.Windows.Forms] Added extension method InitializeWithAvailableUILocales.
- [SIL.Windows.Forms] Added LocalizationIncompleteDlg and LocalizationIncompleteViewModel classes
- [SIL.Windows.Forms] Added property SummaryDisplayMember to CheckedComboBox.
- [SIL.Core] ErrorReport now has a GetErrorReporter() getter function.
- [SIL.Core] ErrorReport exposes a NotifyUserOfProblemWrapper() protected function, which is designed to make it easier for subclasses to add additional NotifyUserOfProblem options
- [SIL.Core] Added AltImplGetUnicodeCategory function to StringExtensions
- [SIL.WritingSystems] Added static class IcuUCharCategoryExtensions with a method ToUnicodeCategory to translate from Character.UCharCategory to System.Globalization.UnicodeCategory.
- [SIL.Windows.Forms.Scripture] Added event InvalidReferencePasted to VerseControl, which is fired whenever an attempt to paste an invalid scripture reference is made.

### Changed

- [SIL.Windows.Forms.WritingSystems] Moved (internal) extension method InitializeWithAvailableUILocales to SIL.Windows.Forms.
- [SIL.Windows.Forms.WritingSystems] Added additional optional localizationIncompleteViewModel parameter to ToolStripExtensions.InitializeWithAvailableUILocales.
- [SIL.Core] If NotifyUserOfProblem is called with a null exception, it will no longer call UsageReporter.ReportException
- Replace deprecated `Mono.Posix` dependency with `Mono.Unix` (#1186)

### Removed

- Removed the "new" DisplayMember property from CheckedComboBox (which overrode the base class member). I don't believe this is a breaking change.


## [9.0.0] - 2022-06-03

### Added

- [SIL.Core] NamePrefix setting and CleanupTempFolder method added to TempFile
- [SIL.Core] Utility methods to remove XML namespaces
- [SIL.Core.Desktop] Serializable class `UpdateSettings` (settings for getting updates)
- [SIL.Windows.Forms] `CssLinkHref` property to `ShowReleaseNotesDialog` to allow linking to CSS
  file for displaying Markdown output.
- [SIL.Scripture] `IScrVerseRef` interface (largely extracted from `VerseRef`)
- [SIL.Windows.Forms] `ParentFormBase` to allow showing a child form that is modal with respect to
  the parent but not application modal
- [SIL.Windows.Forms] `GraphicsManager` class that allows to select desired GTK version.
  Default: GTK2
- [SIL.Windows.Forms] Options for `FlexibleMessageBox` to show in the taskbar and to show on top of other windows
- [SIL.Windows.Forms.DblBundle] virtual method `SelectProjectDlgBase.CreateFileDialog()` to allow
  customization in derived class (#797)
- [SIL.Windows.Forms.SettingProtection] overload of SetSettingsProtection method that takes a ToolStripItem
- [SIL.WritingSystems] Allow specifying an alias to another Writing System for changing between upper- and lowercase
- [SIL.Core] Extension method to get longest useful substring
- [SIL.Core] Extension method IsLikelyWordForming to include letters, format characters, PUA and marks (diacritics, etc.)
- [SIL.Core.Desktop, SIL.Lift, SIL.Linux.Logging] Added .NET Standard 2.0 target.
- [SIL.Core.Desktop] USBDrive API is only supported in .NET Framework.
- [SIL.Windows.Forms] Caller can override the default save image metadata action from the image toolbox
- [SIL.Core, SIL.Windows.Forms] `IErrorReporter` interface added a simpler overload of NotifyUserOfProblem method, which must be implemented by IErrorReporters.
  (It is acceptable for implementers to just fill some parameters then call the original method)
  `ConsoleErrorReporter` and `WinFormsErrorReporter` implement `IErrorReporter`'s new interface method
- [SIL.Core] Added overload of SerializeToFileWithWriteThrough to simplify error handling.
- [SIL.Windows.Forms] Added a CheckedComboBox control
- [SIL.WritingSystems] Added several methods to IetfLanguageTag class to support getting language names.
- [SIL.Windows.Forms.WritingSystems] Added extension method InitializeWithAvailableUILocales
- [SIL.WritingSystems] Added WellKnownSubtag zh-TW.

### Fixed

- [SIL.Windows.Forms] Fix bug where changing `ImageCollection` search language too soon could crash.
- [SIL.Windows.Forms] Fix bug where image license could not be changed from Creative Commons.
- [SIL.Windows.Forms] Fix bug where `PalasoImage` disposes of its `Image` prematurely
- [SIL.Windows.Forms] Save non-CC licenses properly in images
- [SIL.Windows.Forms.Keyboarding] Avoid crashes in cases where Ibus connection dropped
- [SIL.Windows.Forms.Keyboarding] Copy `SIL.Windows.Forms.Keyboarding.dll.config` to output directory
- [SIL.WritingSystems] Fix case mismatch with `needsCompiling` attribute
- [SIL.Windows.Forms.ClearShare.WinFormsUI] Restore default version (4.0) for CC licenses after CC0 was used
- [SIL.Windows.Forms] Layout issues in the ExceptionReportingDialog to prevent overlapping text.

### Changed

- [SIL.WritingSystems] Update `langtags.json` to the latest
- [SIL.Scripture] Made `VerseRef` class implement new `IScrVerseRef` interface
- [SIL.Forms.Scripture] Changed VerseControl to use `IScrVerseRef` and not depend directly on
  `ScrVerse`
- [SIL.Windows.Forms] Removed dependency on gtk-sharp/gdk-sharp; unmanaged libgtk/libgdk libraries
  get loaded dynamically at runtime
- [SIL.Windows.Forms] `PortableClipboard` uses unmanaged libgtk/libgdk methods instead of using
  gtk-sharp
- [SIL.Windows.Forms.SettingProtection] Deprecated ManageComponent method
- [SIL.Scripture] VerseRef.TrySetVerseUnicode: Improve handling of non-decimal numerals and surrogate pair numerals (#1000)
- [SIL.Windows.Forms.WritingSystems] Ignore deprecated region subtags in `ScriptRegionVariantView`(#763)
- [SIL.Windows.Forms.DblBundle] Upgraded to version 5.0 (beta) of `L10NSharp.dll`
- [SIL.Windows.Forms.Keyboarding] Upgraded to version 5.0 (beta) of `L10NSharp.dll`
- [SIL.Windows.Forms.WritingSystems] Upgraded to version 5.0 (beta) of `L10NSharp.dll`
- [SIL.Windows.Forms] Upgraded to version 5.0 (beta) of `L10NSharp.dll`
- [SIL.Core] Corrected logic in extension method GetLongestUsefulCommonSubstring
- [SIL.Windows.Forms.ClearShare.WinFormsUI] Default to CC-BY for new CC licenses
- [SIL.Media] Allow RecordingDeviceIndicator to find new sound input device when there was no selected device (state == NotYetStarted)
- [SIL.Windows.Forms] Internationalized the ExceptionReportingDialog.
- [SIL.Windows.Forms] Corrected typo in the name of AcquireImageControl.SetInitialSearchString
- [SIL.Core] ConsoleErrorReporter logs exception if available
- [SIL.Core, SIL.Windows.Forms] If WinFormsErrorReporter is set as the ErrorReporter, and ErrorReporter.NotifyUserOfProblem(IRepeatNoticePolicy, Exception, String, params object[]) is passed null for the exception, the "Details" button will no longer appear, making this consistent with the no-Exception overload of this method
- [SIL.WritingSystems] Changed behavior of IetfLanguageTag to better handle zh-TW.


## [8.0.0] - 2021-03-04

### Added

- [SIL.DblBundle] `DblMetadata.Load` overload to allow deserialization from a `TextReader`.
- [SIL.Scripture] `Versification.Table.Load` overload to allow deserialization from a `TextReader`.
- [SIL.DblBundle] `TextBundle<TM, TL>.GetVersification` (to replace deprecated `CopyVersificationFile`)
- [SIL.DblBundle] `TextBundle<TM, TL>.GetFonts` (to replace deprecated `CopyFontFiles`)
- [SIL.DblBundle] `TextBundle<TM, TL>.GetLdml` (to replace deprecated `CopyLdmlFile`)
- [SIL.Scripture] `ScrVers.Save` overload to allow serialization to a `TextWriter`.
- [SIL.Scripture] `VerseRef.TrySetVerseUnicode` to set 'verse' and 'verseRef' variables with non-Roman numerals.
- [SIL.Core] `XmlSerializationHelper.Serialize<T>` to allow serialization to a `TextWriter`.
- [SIL.Core] `XmlSerializationHelper.Deserialize<T>` to allow deserialization from a `TextReader`.
- [SIL.Core] `Platform.IsGnomeShell` to detect if executing in a Gnome Shell
- [SIL.Core] `XmlSerializationHelper.SerializeToString<T>` overload to allow caller to specify encoding.
- [SIL.Core] Additional parameter to `ProcessExtensions.RunProcess` to allow redirecting stderr.

### Fixed

- [SIL.Windows.Forms.Keyboarding] Use signed version of `Keyman*Interop.dll` (#865)
- [SIL.Windows.Forms.Keyboarding] Fixed keyboard switching for Ubuntu 18.04 (#887)
- [SIL.Windows.Forms] Use signed versions of `ibusdotnet.dll`, `Interop.WIA.dll`,
  `DialogAdapters.dll`, and `MarkdownDeep.dll` (#865)
- [SIL.Media] Fix missing `irrKlang.NET4.dll` exception by copying it to `lib` folder in output

### Changed

- Add build number to `AssemblyFileVersion`
- Improve nuget symbol packages
- Use NUnit 3 for unit tests
- [SIL.Core, SIL.Core.Desktop] Move several classes back to `SIL.Core` from `SIL.Core.Desktop` to
  make them available to .NET Standard clients:
  - IO/PathUtilities
  - IO/TempFileForSafeWriting
  - Reporting/AnalyticsEventSender
  - Reporting/ConfigurationException
  - Reporting/ConsoleErrorReporter
  - Reporting/ConsoleExceptionHandler
  - Reporting/ErrorReport
  - Reporting/ExceptionHandler
  - Reporting/ExceptionHelper
  - Reporting/Logger
  - Reporting/ReportingSettings
  - Reporting/UsageReporter
- [SIL.Windows.Forms] Remove unnecessary dependency on `NAudio`
- [SIL.Core] Move `HandleUnhandledException()` method from derived classes to base class
- [SIL.Core] `ConsoleExceptionHandler` class is now public
- [SIL.DblBundle.Tests] Create nuget package
- [SIL.Windows.Forms] Use the new Registered trademark logo (in About Box). Remove 132x148 logo.
- [SIL.Windows.Forms] Use [Markdig](https://github.com/lunet-io/markdig) instead of
  [MarkdownDeep.NET](https://www.toptensoftware.com/markdowndeep/)

### Deprecated

- [SIL.Core] Deprecate `ExceptionHandler.Init()` method in favor of more explicit version
  `ExceptionHandler.Init(ExceptionHandler)`, e.g. `ExceptionHandler.Init(new WinFormsExceptionHandler())`
- [SIL.Core] Deprecate `HttpUtilityFromMono` class. Use `System.Web.HttpUtility` instead.
- [SIL.DblBundle] Deprecate `TextBundle.CopyVersificationFile`, `CopyFontFiles` and
  `CopyLdmlFile` in favor of `GetVersificationFile`, `GetFontFiles`, and `GetLdmlFile`.

### Removed

- [SIL.NUnit3Compatibility] Remove this project because we're using NUnit 3 now.


## [7.0.0] - 2019-08-29

### Added

- [SIL.Core] new properties for processor architecture: `Platform.ProcessArchitecture` and
  `Platform.IsRunning64Bit`
- [SIL.NUnit3Compatibility] new project/package that allows to use NUnit3 syntax with NUnit2
  projects

[Unreleased]: https://github.com/sillsdev/libpalaso/compare/v20.1.0...master
[20.1.0]: https://github.com/sillsdev/libpalaso/compare/v20.0.0...v20.1.0
[20.0.0]: https://github.com/sillsdev/libpalaso/compare/v19.0.0...v20.0.0
[19.0.0]: https://github.com/sillsdev/libpalaso/compare/v18.0.0...v19.0.0
[18.0.0]: https://github.com/sillsdev/libpalaso/compare/v17.0.0...v18.0.0
[17.0.0]: https://github.com/sillsdev/libpalaso/compare/v16.2.0...v17.0.0
[16.2.0]: https://github.com/sillsdev/libpalaso/compare/v16.1.0...v16.2.0
[16.1.0]: https://github.com/sillsdev/libpalaso/compare/v16.0.0...v16.1.0
[16.0.0]: https://github.com/sillsdev/libpalaso/compare/v15.0.0...v16.0.0
[15.0.0]: https://github.com/sillsdev/libpalaso/compare/v14.1.1...v15.0.0
[14.1.1]: https://github.com/sillsdev/libpalaso/compare/v14.1.0...v14.1.1
[14.1.0]: https://github.com/sillsdev/libpalaso/compare/v14.0.0...v14.1.0
[14.0.0]: https://github.com/sillsdev/libpalaso/compare/v13.0.1...v14.0.0
[13.0.1]: https://github.com/sillsdev/libpalaso/compare/v13.0.0...v13.0.1
[13.0.0]: https://github.com/sillsdev/libpalaso/compare/v12.0.1...v13.0.0
[12.0.1]: https://github.com/sillsdev/libpalaso/compare/v12.0.0...v12.0.1
[12.0.0]: https://github.com/sillsdev/libpalaso/compare/v11.0.1...v12.0.0
[11.0.1]: https://github.com/sillsdev/libpalaso/compare/v11.0.0...v11.0.1
[11.0.0]: https://github.com/sillsdev/libpalaso/compare/v10.1.0...v11.0.0
[10.1.0]: https://github.com/sillsdev/libpalaso/compare/v10.0.0...v10.1.0
[10.0.0]: https://github.com/sillsdev/libpalaso/compare/v9.0.0...v10.0.0
[9.0.0]: https://github.com/sillsdev/libpalaso/compare/v8.0.0...v9.0.0
[8.0.0]: https://github.com/sillsdev/libpalaso/compare/v7.0.0...v8.0.0
[7.0.0]: https://github.com/sillsdev/libpalaso/compare/v5.0...v7.0.0

### Changed

- Create nuget packages
- [SIL.Media] `IAudioRecorder.SelectedDevice` now returns a `IRecordingDevice` which both the
  NAudio and AlsaAudio `RecordingDevice` implement. This allows to use the same assembly
  on both Windows and Linux (although the limitations what works and what doesn't work remain the
  same)
- [SIL.Media] cleanup of `AudioSession` API: rename `AudioIrrKlangSession` to `WindowsAudioSession`.
  `AudioAlsaSession` and `WindowsAudioSession` are now internal (they were never intended to
  be used directly)
- [SIL.Media] move some interfaces around so that they live in `SIL.Media` instead of
  `SIL.Media.Naudio`: `IAudioRecorder`, `RecordingState`, `IAudioPlayer`
