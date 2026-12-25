// SPDX-License-Identifier: MPL-2.0
namespace EasLoginHelper;

internal static class IpgSelfTest
{
    internal const string Argument = "--ipg-selftest";

    internal static int Run()
    {
        var results = new Dictionary<string, bool>();
        var testDirectory = Path.Combine(Path.GetTempPath(), "EasLoginHelper-ipg-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDirectory);
        var settingsPath = Path.Combine(testDirectory, "settings.json");
        var error = "";
        try
        {
            // 1. Menu classification across English/Chinese/unencrypted/no-permission/not-installed
            var enEncrypted = IpgShellDecryptor.ClassifyMenu("sample.docx", [
                new("Decrypt file", "Decrypt file ", false, 1, false),
                new("Encrypted File System", "", false, 0, true),
                new("Fast Encryption", "Fast Encryption", true, 2, false),
                new("Request decryption", "Request decryption", false, 4, false)
            ]);
            var zhEncrypted = IpgShellDecryptor.ClassifyMenu("sample.docx", [
                new("文档加密系统", "", false, 0, true),
                new("快速加密", "", true, 1, false),
                new("解密文件", "", false, 2, false)
            ]);
            var unencrypted = IpgShellDecryptor.ClassifyMenu("plain.md", [
                new("Decrypt file", "Decrypt file ", true, 1, false),
                new("Fast Encryption", "Fast Encryption", false, 2, false),
                new("Request decryption", "Request decryption", true, 4, false)
            ]);
            var noPerm = IpgShellDecryptor.ClassifyMenu("locked.docx", [
                new("Decrypt file", "Decrypt file ", true, 1, false),
                new("Fast Encryption", "Fast Encryption", true, 2, false),
                new("Request decryption", "Request decryption", false, 4, false)
            ]);
            var notInstalled = IpgShellDecryptor.ClassifyMenu("other.txt", [
                new("打开(&O)", "open", false, 1, false),
                new("属性(&R)", "properties", false, 2, false)
            ]);
            var accelEncrypted = IpgShellDecryptor.ClassifyMenu("sample.xlsx", [
                new("文档加密系统(&S)", "", false, 0, true),
                new("快速加密(&E)", "", true, 1, false),
                new("解密文件(&D)...", "", false, 3, false)
            ]);
            var invalidOffsetEncrypted = IpgShellDecryptor.ClassifyMenu("sample.xlsx", [
                new("解密文件", "", false, IpgShellDecryptor.InvalidCommandOffset, false)
            ]);
            IpgMenuItemSnapshot[] rootOnlyMenu = [new("文档加密系统", "", false, 0, true)];
            results["IpgMenuClassification"] =
                enEncrypted.State == IpgFileState.EncryptedCanDecrypt && enEncrypted.DecryptCommandOffset == 1 &&
                zhEncrypted.State == IpgFileState.EncryptedCanDecrypt && zhEncrypted.DecryptCommandOffset == 2 &&
                accelEncrypted.State == IpgFileState.EncryptedCanDecrypt && accelEncrypted.DecryptCommandOffset == 3 &&
                invalidOffsetEncrypted.State == IpgFileState.EncryptedCanDecrypt && invalidOffsetEncrypted.DecryptCommandOffset is null &&
                IpgShellDecryptor.HasUnexpandedIpgRootOnly(rootOnlyMenu) &&
                !IpgShellDecryptor.HasUnexpandedIpgRootOnly([
                    new("文档加密系统", "", false, 0, true),
                    new("快速加密", "", false, 1, false)
                ]) &&
                unencrypted.State == IpgFileState.NotEncrypted &&
                noPerm.State == IpgFileState.EncryptedNoPermission &&
                notInstalled.State == IpgFileState.IpgNotInstalled &&
                IpgExplorerShellProxy.IsDecryptVerbName("解密文件") &&
                IpgExplorerShellProxy.IsDecryptVerbName("解密文件(&D)") &&
                IpgExplorerShellProxy.IsDecryptVerbName("解密文件(&D)...") &&
                IpgExplorerShellProxy.IsDecryptVerbName("&Decrypt file") &&
                !IpgExplorerShellProxy.IsDecryptVerbName("申请解密") &&
                !IpgExplorerShellProxy.IsDecryptVerbName("申请解密(&R)") &&
                !IpgExplorerShellProxy.IsDecryptVerbName("Request decryption") &&
                IpgExplorerShellProxy.IsAnyIpgVerbName("申请解密") &&
                IpgExplorerShellProxy.IsAnyIpgVerbName("申请外发") &&
                IpgExplorerShellProxy.ClassifyExplorerVerbs("locked.docx", ["打开(&O)", "解密文件(&D)"], overlayLocked: true).State == IpgFileState.EncryptedCanDecrypt &&
                IpgExplorerShellProxy.ClassifyExplorerVerbs("plain.docx", ["打开(&O)", "申请解密", "申请外发"], overlayLocked: false).State == IpgFileState.NotEncrypted &&
                IpgExplorerShellProxy.ClassifyExplorerVerbs("locked.docx", ["打开(&O)", "申请解密", "申请外发"], overlayLocked: true).State == IpgFileState.ExplorerProxyReady &&
                IpgExplorerShellProxy.ClassifyExplorerVerbs("locked.docx", ["打开(&O)"], overlayLocked: true).State == IpgFileState.ExplorerProxyReady &&
                IpgExplorerShellProxy.ClassifyExplorerVerbs("plain.txt", ["打开(&O)", "属性(&R)"], overlayLocked: false).State == IpgFileState.IpgNotInstalled;

            // 2. Folder enumeration, temp/Office lock file skipping, and IPG internal folder skipping
            var subDir = Path.Combine(testDirectory, "sub");
            var baksdDir = Path.Combine(testDirectory, "$baksd");
            Directory.CreateDirectory(subDir);
            Directory.CreateDirectory(baksdDir);
            var normalFile = Path.Combine(testDirectory, "report.txt");
            var lockFile = Path.Combine(testDirectory, "~$report.docx");
            var tmpFile = Path.Combine(testDirectory, "draft.tmp");
            var nestedFile = Path.Combine(subDir, "nested.txt");
            var baksdFile = Path.Combine(baksdDir, "backup.docx");
            File.WriteAllText(normalFile, "ok");
            File.WriteAllText(lockFile, "lock");
            File.WriteAllText(tmpFile, "tmp");
            File.WriteAllText(nestedFile, "nested");
            File.WriteAllText(baksdFile, "bak");
            var oldTime = DateTime.UtcNow.AddHours(-2);
            File.SetCreationTimeUtc(normalFile, oldTime);
            File.SetLastWriteTimeUtc(normalFile, oldTime);
            var dirTarget = new IpgTargetEntry { Path = testDirectory, IsDirectory = true };
            var flat = IpgShellDecryptor.EnumerateFiles(dirTarget, includeSubdirectories: false);
            var deep = IpgShellDecryptor.EnumerateFiles(dirTarget, includeSubdirectories: true);
            var incremental = IpgShellDecryptor.EnumerateFilesDetailed(dirTarget, includeSubdirectories: true, sinceUtc: DateTime.UtcNow.AddMinutes(-5));
            using var cancelledCts = new CancellationTokenSource();
            cancelledCts.Cancel();
            var cancelledEnum = IpgShellDecryptor.EnumerateFiles(dirTarget, includeSubdirectories: true, cancelledCts.Token);
            results["IpgFileEnumeration"] =
                flat.Count == 1 && flat.Contains(normalFile, StringComparer.OrdinalIgnoreCase) &&
                deep.Count == 2 && deep.Contains(nestedFile, StringComparer.OrdinalIgnoreCase) &&
                !deep.Contains(baksdFile, StringComparer.OrdinalIgnoreCase) &&
                incremental.IncrementalApplied &&
                incremental.SkippedHistoricalCount == 1 &&
                incremental.Files.Length == 1 &&
                incremental.Files.Contains(nestedFile, StringComparer.OrdinalIgnoreCase) &&
                cancelledEnum.Count == 0;

            // 3. Settings store persistence, normalization & dedup (directory-only)
            var ipgStorePath = Path.Combine(testDirectory, "ipg-decrypt.json");
            var ipgStore = new IpgDecryptSettingsStore(ipgStorePath);
            var added = ipgStore.AddTargets([
                (normalFile, false),
                (testDirectory + Path.DirectorySeparatorChar, true),
                (testDirectory.ToUpperInvariant(), true),
                (subDir, true)
            ]);
            var defaultSilentOff = !ipgStore.Current.SilentDecrypt;
            var defaultHidden = !ipgStore.Current.FeatureUnlocked;
            ipgStore.Update(s => { s.FeatureUnlocked = true; s.AutoDecryptEnabled = true; s.IncludeSubdirectories = false; s.SilentDecrypt = true; });
            var watermark = new DateTime(2026, 12, 9, 2, 30, 0, DateTimeKind.Utc);
            ipgStore.UpdateTargetWatermark(ipgStore.Current.Targets[0].Id, watermark);
            var reloaded = new IpgDecryptSettingsStore(ipgStorePath);
            results["IpgSettingsStore"] =
                defaultSilentOff &&
                defaultHidden &&
                reloaded.Current.FeatureUnlocked &&
                added == 2 &&
                reloaded.Current.Targets.Count == 2 &&
                reloaded.Current.Targets.All(t => t.IsDirectory) &&
                reloaded.Current.Targets[0].LastScannedUtc == watermark &&
                reloaded.Current.AutoDecryptEnabled &&
                !reloaded.Current.IncludeSubdirectories &&
                reloaded.Current.SilentDecrypt &&
                reloaded.RemoveTargets([reloaded.Current.Targets[0].Id]) == 1 &&
                reloaded.Current.Targets.Count == 1;

            int mutedSessions;
            using (var scope = new IpgSilentDecryptScope(true))
            {
                scope.EnsureActivated();
                mutedSessions = scope.MutedSessionCount;
            }
            results["IpgPopupMatcher"] =
                IpgPopupSuppressor.MatchesCompletionDialog("#32770", "信息", ["解密文件完成！", "确定"]) &&
                IpgPopupSuppressor.MatchesCompletionDialog("#32770", "提示", ["解密成功！", "确定"]) &&
                IpgPopupSuppressor.MatchesCompletionDialog("#32770", "Information", ["Decrypt file complete", "OK"]) &&
                !IpgPopupSuppressor.MatchesCompletionDialog("#32770", "信息", ["文件正被占用，无法解密", "确定"]) &&
                !IpgPopupSuppressor.MatchesCompletionDialog("#32770", "信息", ["解密完成，但部分文件失败", "确定"]) &&
                !IpgPopupSuppressor.MatchesCompletionDialog("WindowsForms10.Window.8.app.0", "审计软件自动登录助手", ["解密文件完成！"]) &&
                IpgPopupSuppressor.IsIpgHelperProcessName("sdhelper2.exe") &&
                !IpgPopupSuppressor.IsIpgHelperProcessName("notepad.exe") &&
                mutedSessions >= 1;

            var nativeZip = Path.Combine(testDirectory, "native.zip");
            var native7z = Path.Combine(testDirectory, "native.7z");
            var nativeXlsx = Path.Combine(testDirectory, "native.xlsx");
            var customZip = Path.Combine(testDirectory, "custom.zip");
            File.WriteAllBytes(nativeZip, [0x50, 0x4B, 0x03, 0x04, 0, 0]);
            File.WriteAllBytes(native7z, [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C]);
            File.WriteAllBytes(nativeXlsx, [0x50, 0x4B, 0x03, 0x04, 0, 0]);
            File.WriteAllBytes(customZip, [0x53, 0x5A, 0x4B, 0x4A, 0x3D, 0xA7]);
            var noValidDialog = new IpgTerminalDialog(1, IpgTerminalDialogKind.NoValidFile, "信息", "没有合法的文件");
            var failureDialog = new IpgTerminalDialog(2, IpgTerminalDialogKind.Failure, "错误",
                "解密文件完成！有1个文件解密失败！[code 0x40004]");
            results["IpgTerminalResultMapping"] =
                IpgShellDecryptor.HasNativeContainerSignature(nativeZip) &&
                IpgShellDecryptor.HasNativeContainerSignature(native7z) &&
                IpgShellDecryptor.HasNativeContainerSignature(nativeXlsx) &&
                !IpgShellDecryptor.HasNativeContainerSignature(customZip) &&
                !IpgShellDecryptor.HasNativeContainerSignature(normalFile) &&
                IpgPopupSuppressor.ClassifyTerminalDialog("#32770", "信息", ["没有合法的文件", "确定"]) == IpgTerminalDialogKind.NoValidFile &&
                IpgPopupSuppressor.ClassifyTerminalDialog("#32770", "信息", ["没有需要解密的文件", "确定"]) == IpgTerminalDialogKind.NoValidFile &&
                IpgPopupSuppressor.ClassifyTerminalDialog("#32770", "错误", [failureDialog.Text, "确定"]) == IpgTerminalDialogKind.Failure &&
                IpgPopupSuppressor.ClassifyTerminalDialog("#32770", "信息", ["解密文件完成！", "确定"]) == IpgTerminalDialogKind.Success &&
                IpgPopupSuppressor.ClassifyTerminalDialog("#32770", "正在处理", ["请稍等...", "取消"]) == IpgTerminalDialogKind.None &&
                IpgDecryptMonitor.MapTerminalDialog(nativeZip, noValidDialog)?.Outcome == IpgDecryptOutcome.AlreadyDecrypted &&
                IpgDecryptMonitor.MapTerminalDialog(customZip, failureDialog)?.Outcome == IpgDecryptOutcome.Failed &&
                IpgDecryptMonitor.MapTerminalDialog(customZip, failureDialog)?.Detail.Contains("0x40004", StringComparison.OrdinalIgnoreCase) == true;

            // Container guard must preserve encrypted .xlsx/.zip when menu or overlay indicates encryption
            // (or overlay is unavailable without an explicit unencrypted menu signal), while still filtering plain containers.
            IpgMenuItemSnapshot[] encryptedContainerMenu = [
                new("快速加密", "Fast Encryption", true, 1, false),
                new("解密文件", "Decrypt file ", false, 2, false)
            ];
            IpgMenuItemSnapshot[] plainContainerMenu = [
                new("快速加密", "Fast Encryption", false, 1, false),
                new("解密文件", "Decrypt file ", false, 2, false)
            ];
            IpgMenuItemSnapshot[] decryptOnlyMenu = [
                new("解密文件", "Decrypt file ", false, 2, false)
            ];
            var baseCanDecrypt = new IpgFileInspection(nativeXlsx, IpgFileState.EncryptedCanDecrypt, "已加密（可解密）", 2);
            var tailProbePath = Path.Combine(testDirectory, "tail-check.bin");
            var tailData = new byte[256];
            File.WriteAllBytes(tailProbePath, tailData);
            var fixedTime = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(tailProbePath, fixedTime);
            var snapBefore = IpgExplorerShellProxy.CaptureFileSnapshot(tailProbePath);
            tailData[^1] = 0xAB;
            File.WriteAllBytes(tailProbePath, tailData);
            File.SetLastWriteTimeUtc(tailProbePath, fixedTime);
            var snapAfter = IpgExplorerShellProxy.CaptureFileSnapshot(tailProbePath);
            results["IpgContainerAndWatermarkGuards"] =
                IpgShellDecryptor.GuardNativeContainerInspection(baseCanDecrypt, encryptedContainerMenu, _ => IpgOverlayCheckResult.NotLocked).State == IpgFileState.EncryptedCanDecrypt &&
                IpgShellDecryptor.GuardNativeContainerInspection(baseCanDecrypt, encryptedContainerMenu, _ => IpgOverlayCheckResult.Unavailable).State == IpgFileState.EncryptedCanDecrypt &&
                IpgShellDecryptor.GuardNativeContainerInspection(baseCanDecrypt, decryptOnlyMenu, _ => IpgOverlayCheckResult.Unavailable).State == IpgFileState.EncryptedCanDecrypt &&
                IpgShellDecryptor.GuardNativeContainerInspection(baseCanDecrypt, decryptOnlyMenu, _ => IpgOverlayCheckResult.Locked).State == IpgFileState.EncryptedCanDecrypt &&
                IpgShellDecryptor.GuardNativeContainerInspection(baseCanDecrypt, plainContainerMenu, _ => IpgOverlayCheckResult.NotLocked).State == IpgFileState.NotEncrypted &&
                IpgShellDecryptor.GuardNativeContainerInspection(baseCanDecrypt, plainContainerMenu, _ => IpgOverlayCheckResult.Unavailable).State == IpgFileState.NotEncrypted &&
                IpgShellDecryptor.IsSkippedPath(baksdFile) &&
                !IpgShellDecryptor.IsSkippedPath(nestedFile) &&
                IpgExplorerShellProxy.SnapshotChanged(snapBefore, snapAfter) &&
                IpgDecryptMonitor.ShouldAdvanceWatermarkAfterInspect(0, 0, 0, 0, 0) &&
                !IpgDecryptMonitor.ShouldAdvanceWatermarkAfterInspect(0, 0, 0, 1, 0) &&
                !IpgDecryptMonitor.ShouldAdvanceWatermarkAfterInspect(0, 0, 0, 0, 1) &&
                !IpgDecryptMonitor.ShouldAdvanceWatermarkAfterInspect(0, 0, 1, 0, 0) &&
                IpgDecryptMonitor.ShouldAdvanceWatermarkAfterProcess(false, false, 0, 0, 0, 0, 0) &&
                !IpgDecryptMonitor.ShouldAdvanceWatermarkAfterProcess(false, false, 0, 0, 1, 0, 0) &&
                !IpgDecryptMonitor.ShouldAdvanceWatermarkAfterProcess(false, false, 0, 0, 0, 1, 0) &&
                !IpgDecryptMonitor.ShouldAdvanceWatermarkAfterProcess(false, false, 0, 0, 0, 0, 1) &&
                IpgDecryptMonitor.IsRetryableFailureCategory("检查失败") &&
                IpgDecryptMonitor.IsRetryableFailureCategory("菜单未响应") &&
                !IpgDecryptMonitor.IsRetryableFailureCategory("无解密权限");

            // Streaming batch enumeration must deliver incremental files progressively in small batches
            // without waiting for full tree traversal, while skipping historical files and $baksd.
            var streamRoot = Path.Combine(testDirectory, "stream");
            var streamSub1 = Path.Combine(streamRoot, "a");
            var streamSub2 = Path.Combine(streamRoot, "b");
            var streamBaksd = Path.Combine(streamRoot, "$baksd");
            Directory.CreateDirectory(streamSub1);
            Directory.CreateDirectory(streamSub2);
            Directory.CreateDirectory(streamBaksd);
            var sOld = Path.Combine(streamRoot, "old.txt");
            var sNew1 = Path.Combine(streamRoot, "new1.txt");
            var sNew2 = Path.Combine(streamSub1, "new2.txt");
            var sNew3 = Path.Combine(streamSub2, "new3.txt");
            var sBak = Path.Combine(streamBaksd, "bak.txt");
            File.WriteAllText(sOld, "old");
            File.WriteAllText(sNew1, "1");
            File.WriteAllText(sNew2, "2");
            File.WriteAllText(sNew3, "3");
            File.WriteAllText(sBak, "bak");
            File.SetCreationTimeUtc(sOld, oldTime);
            File.SetLastWriteTimeUtc(sOld, oldTime);
            var streamTarget = new IpgTargetEntry { Path = streamRoot, IsDirectory = true };
            var streamedFiles = new List<string>();
            var streamedSkipped = 0;
            var batchCount = 0;
            var firstBatchBeforeEnd = false;
            using (var session = new IpgFileEnumerationSession(streamTarget, includeSubdirectories: true, sinceUtc: DateTime.UtcNow.AddMinutes(-5)))
            {
                while (true)
                {
                    var batch = session.ReadNextBatch(maxFiles: 1, maxSkippedPerBatch: 100);
                    batchCount++;
                    if (batchCount == 1 && batch.Files.Length == 1 && batch.HasMore)
                        firstBatchBeforeEnd = true;
                    streamedFiles.AddRange(batch.Files);
                    streamedSkipped += batch.SkippedHistoricalDelta;
                    if (!batch.HasMore) break;
                }
            }
            var liveStreamingLabel = IpgDecryptMonitor.FormatLiveProgressText(true, 12, null, 3, 0);
            var liveKnownTotalLabel = IpgDecryptMonitor.FormatLiveProgressText(false, 5, 10, 0, 0);
            var liveSkippedLabel = IpgDecryptMonitor.FormatLiveProgressText(true, 0, null, 0, 500);
            results["IpgStreamingScanAndDecrypt"] =
                firstBatchBeforeEnd &&
                batchCount >= 3 &&
                streamedSkipped == 1 &&
                streamedFiles.Count == 3 &&
                streamedFiles.Contains(sNew1, StringComparer.OrdinalIgnoreCase) &&
                streamedFiles.Contains(sNew2, StringComparer.OrdinalIgnoreCase) &&
                streamedFiles.Contains(sNew3, StringComparer.OrdinalIgnoreCase) &&
                !streamedFiles.Contains(sOld, StringComparer.OrdinalIgnoreCase) &&
                !streamedFiles.Contains(sBak, StringComparer.OrdinalIgnoreCase) &&
                liveStreamingLabel == "增量扫描并解密（已查 12，已解密 3）" &&
                liveKnownTotalLabel == "扫描并解密（5/10）" &&
                liveSkippedLabel == "增量扫描并解密（已跳过 500 历史）";

            // 4. Real Shell IContextMenu read-only inspection on a clean temp file (never mutates/decrypts)
            var realInspect = IpgShellDecryptor.InspectFile(normalFile);
            results["IpgShellReadOnlyInspect"] =
                realInspect.State is IpgFileState.NotEncrypted or IpgFileState.IpgNotInstalled;

            // 5. Main window hidden-by-default IPG tab, 10-clicks-in-10s unlock, 4-tab switching, and appearance updates
            File.WriteAllText(settingsPath, """{"SchemaVersion":2,"Eas":{"Accounts":[]},"NewEra":{"Accounts":[]},"SelectedModule":0}""");
            var desktop = new SettingsStore(settingsPath, persistMigration: false);
            var clock = new TestClock();
            using var worker = new WebsiteWorkerClient();
            worker.Dispose();
            using var form = new AccountsForm(desktop, new AccountService(desktop, new CredentialVault()), worker, clock: clock);
            var unlockedEventCount = 0;
            form.IpgFeatureUnlocked += () => unlockedEventCount++;
            var controls = Descendants(form).ToArray();
            var ipgPanel = controls.OfType<IpgDecryptPanel>().Single();
            var sitePanel = controls.OfType<WebsitePanel>().Single();
            var split = controls.OfType<SplitContainer>().Single();
            var tabs = controls.OfType<ModuleTabButton>().ToArray();
            var easTab = tabs.Single(t => t.Text == "EAS快捷登录");
            var newEraTab = tabs.Single(t => t.Text == "新纪元快捷登录");
            var ipgTab = tabs.Single(t => t.Text == IpgDecrypt.ModuleTitle);
            var signature = controls.OfType<Label>().Single(t => t.Text == UiTheme.Signature);
            var notice = controls.OfType<Label>().Single(t => t.Text == "该功能旨仅供学习参考用途");
            var ipgGrid = Descendants(ipgPanel).OfType<DataGridView>().Single();
            var rowMenu = ipgGrid.ContextMenuStrip!;
            var rowMenuTexts = rowMenu.Items.Cast<ToolStripItem>().Select(i => i.Text ?? "").ToArray();
            results["IpgPanelInMainWindow"] = ipgPanel.FindForm() == form &&
                tabs.Select(t => t.Text).SequenceEqual(["EAS快捷登录", "新纪元快捷登录", "网站快捷登录", "IPG快捷解密"]) &&
                !ipgTab.Visible &&
                rowMenuTexts.Length == 2 &&
                rowMenuTexts[0].StartsWith("查看失败文件", StringComparison.Ordinal) &&
                rowMenuTexts[1] == "在资源管理器中定位" &&
                Descendants(ipgPanel).OfType<RoundedButton>().All(b => b.Text != "添加文件") &&
                Descendants(ipgPanel).OfType<RoundedButton>().Any(b => b.Text == "添加文件夹") &&
                Descendants(ipgPanel).OfType<RoundedButton>().Any(b => b.Text == "移除文件夹") &&
                Descendants(ipgPanel).OfType<RoundedButton>().Any(b => b.Text == "停止扫描" && !b.Enabled) &&
                Descendants(ipgPanel).OfType<CheckBox>().Any(c => c.Text == "静默解密（无提示弹窗）" && !c.Checked);

            form.Opacity = 0;
            form.ShowInTaskbar = false;
            form.Show();
            System.Windows.Forms.Application.DoEvents();
            var initiallyThreeVisible = tabs.Where(t => t.Visible).Select(t => t.Text)
                .SequenceEqual(["EAS快捷登录", "新纪元快捷登录", "网站快捷登录"]);

            // 9 clicks within 10s must NOT unlock
            for (var i = 0; i < 9; i++) { easTab.PerformClick(); clock.Now += TimeSpan.FromMilliseconds(500); }
            var stillHiddenAfter9 = !ipgTab.Visible && !notice.Visible && unlockedEventCount == 0;

            // Clicking another tab resets streak, so 5 clicks after switch must NOT unlock
            newEraTab.PerformClick();
            for (var i = 0; i < 5; i++) { easTab.PerformClick(); clock.Now += TimeSpan.FromMilliseconds(300); }
            var stillHiddenAfterBreak = !ipgTab.Visible && unlockedEventCount == 0;

            // Advancing past 10s window expires previous clicks, so 5 more clicks must NOT unlock
            clock.Now += TimeSpan.FromSeconds(11);
            for (var i = 0; i < 5; i++) { easTab.PerformClick(); clock.Now += TimeSpan.FromMilliseconds(300); }
            var stillHiddenAfterTimeout = !ipgTab.Visible && unlockedEventCount == 0;

            // 5 more consecutive clicks within the same 10s window (10 total in <10s) MUST unlock
            for (var i = 0; i < 5; i++) { easTab.PerformClick(); clock.Now += TimeSpan.FromMilliseconds(300); }
            System.Windows.Forms.Application.DoEvents();
            var unlockedNow = ipgTab.Visible && unlockedEventCount == 1 &&
                IpgDecryptSettingsStore.ForSettings(desktop).Current.FeatureUnlocked;

            // Reopening with the same settings preserves unlocked visibility
            bool persistedOnReopen;
            using (var reopened = new AccountsForm(desktop, new AccountService(desktop, new CredentialVault()), worker))
            {
                reopened.Opacity = 0;
                reopened.ShowInTaskbar = false;
                reopened.Show();
                System.Windows.Forms.Application.DoEvents();
                persistedOnReopen = Descendants(reopened).OfType<ModuleTabButton>()
                    .Single(t => t.Text == IpgDecrypt.ModuleTitle).Visible;
            }
            results["IpgHiddenUnlockGesture"] = initiallyThreeVisible && stillHiddenAfter9 &&
                stillHiddenAfterBreak && stillHiddenAfterTimeout && unlockedNow && persistedOnReopen;

            var switched = true;
            var footerOk = !notice.Visible;
            foreach (var tab in tabs.Reverse().Concat(tabs))
            {
                tab.PerformClick();
                System.Windows.Forms.Application.DoEvents();
                var website = tab.Text == Website.ModuleTitle;
                var ipg = tab.Text == IpgDecrypt.ModuleTitle;
                footerOk &= signature.Visible && notice.Visible == ipg;
                switched &= tab.Primary && tabs.Count(t => t.Primary) == 1 &&
                    sitePanel.Visible == website && ipgPanel.Visible == ipg && split.Visible == (!website && !ipg);
            }
            ipgTab.PerformClick();
            foreach (var width in new[] { 960, 460, 960 })
            {
                form.ClientSize = new Size(width * form.DeviceDpi / 96, 600 * form.DeviceDpi / 96);
                System.Windows.Forms.Application.DoEvents();
                footerOk &= notice.Visible && signature.Parent == notice.Parent &&
                    !signature.Bounds.IntersectsWith(notice.Bounds) && notice.Parent!.ClientRectangle.Contains(notice.Bounds) &&
                    (width == 460 || notice.Left >= signature.Right);
            }
            results["IpgOnlyFooter"] = footerOk;
            var menu = controls.OfType<RoundedButton>().Single(b => b.AccessibleName == "外观").ContextMenuStrip!;
            foreach (var choice in menu.Items.OfType<ToolStripMenuItem>().Where(c => c.Tag is UiPalette))
                choice.PerformClick();
            using var failedDialog = new IpgFailedFilesForm(testDirectory, [
                new IpgFailedFileRecord(normalFile, "解密失败", "测试失败详情", DateTime.UtcNow)
            ]);
            failedDialog.Opacity = 0;
            failedDialog.ShowInTaskbar = false;
            failedDialog.Show();
            System.Windows.Forms.Application.DoEvents();
            var failedGrid = Descendants(failedDialog).OfType<DataGridView>().Single();
            var failedDialogOk = failedGrid.Rows.Count == 1;
            results["IpgTableHeaders"] = GridSelfTest.HeadersFit(ipgGrid) && GridSelfTest.HeadersFit(failedGrid);
            results["FourTabSwitchingAndTheme"] = switched && ipgPanel.BackColor == form.BackColor && failedDialogOk;
        }
        catch (Exception failure) { error = failure.GetType().Name + ": " + failure.Message; }
        finally
        {
            if (Directory.Exists(testDirectory))
            {
                try { Directory.Delete(testDirectory, true); }
                catch (IOException) { }
            }
        }

        var success = error.Length == 0 && results.Count == 13 && results.Values.All(value => value);
        SettingsStore.WriteAtomically(Path.Combine(SettingsStore.DataDirectory, "ipg-selftest.json"),
            new { Success = success, Checks = results, ErrorCode = error, CreatedUtc = DateTime.UtcNow });
        return success ? 0 : 1;
    }

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    private sealed class TestClock : TimeProvider
    {
        internal DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
