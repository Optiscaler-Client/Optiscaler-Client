// Phase 3 presentation split: ManageGameWindow member group.
using System;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using OptiscalerClient.Models;
using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using Avalonia.Controls.Shapes;

using Avalonia.Layout;
using OptiscalerClient.Services;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using System.Collections.Generic;
using OptiscalerClient.Helpers;
using OptiscalerClient.Views.Presentation;
using Avalonia.Input;
using Avalonia.VisualTree;


namespace OptiscalerClient.Views
{
    public partial class ManageGameWindow
    {
        private int _compatSidebarToggleVersion;

        private void SetupUI()
        {
            var txtGameName = this.FindControl<TextBlock>("TxtGameName");
            var txtInstallPath = this.FindControl<TextBlock>("TxtInstallPath");
            var txtGameNameEdit = this.FindControl<TextBox>("TxtGameNameEdit");
            var imgGameCover = this.FindControl<Image>("ImgGameCover");

            // Tooltip carries the full name for the titles too long for the two lines the
            // TextBlock wraps to before it ellipsizes.
            if (txtGameName != null)
            {
                txtGameName.Text = _game.Name;
                ToolTip.SetTip(txtGameName, _game.Name);
            }
            if (txtInstallPath != null) txtInstallPath.Text = _game.InstallPath;
            if (txtGameNameEdit != null) txtGameNameEdit.Text = _game.Name;
            TrySetCoverImage(imgGameCover, _game.CoverImageUrl);

            PopulateInstallActionCombos();
            SetupFrameGenerationButton();
            SetupUpscalingQualitySelector();
            SetupOutputUpscalerSelector();
            UpdateStatus();
            LoadComponents();
            ConfigureAdditionalComponents();
            CheckIfAntiCheat();
            PopulateCompatibilitySidebar();
            SetupFrameGenerationButton();
            SetupUpscalingQualitySelector();
            SetupOutputUpscalerSelector();

        }

        /// <summary>
        /// Fills the "Recommended Config" sidebar from the locally cached Compatibility List
        /// (already refreshed at app startup by CompatibilityListService — this is a pure,
        /// synchronous, network-free local lookup, safe to call while building the window).
        /// </summary>
        private void PopulateCompatibilitySidebar()
        {
            var pnlFound = this.FindControl<StackPanel>("PnlCompatFound");
            var pnlNotFound = this.FindControl<StackPanel>("PnlCompatNotFound");
            var pnlFetching = this.FindControl<Border>("PnlCompatFetching");
            if (pnlFound == null || pnlNotFound == null) return;

            _wikiPageUrl = null;
            _injectionMethodAutoSelected = false;
            var pnlWikiDetails = this.FindControl<StackPanel>("PnlWikiDetailsSection");
            var pnlWikiFetching = this.FindControl<Border>("PnlWikiFetching");
            var btnGameWikiLink = this.FindControl<Button>("BtnGameWikiLink");
            if (pnlWikiDetails != null) pnlWikiDetails.IsVisible = false;
            if (pnlWikiFetching != null) pnlWikiFetching.IsVisible = false;
            if (btnGameWikiLink != null) btnGameWikiLink.IsVisible = false;
            if (pnlFetching != null) pnlFetching.IsVisible = false;
            StopWikiFetchingAnimation();

            var compatService = _viewServices.CompatibilityList;
            if (!compatService.TryGetForGame(_game.Name, out var entry) || entry == null)
            {
                pnlFound.IsVisible = false;
                _compatEntry = null;
                if (_viewServices.CompatibilityList.IsRefreshInProgress)
                {
                    ShowCompatibilityListFetchingState();
                }
                else
                {
                    pnlNotFound.IsVisible = true;
                }
                return;
            }

            StopWaitingForCompatibilityRefresh();
            _compatEntry = entry;
            var hasWikiPage = !string.IsNullOrEmpty(entry.WikiPageSlug);

            // Show whatever's already cached immediately, even if stale — never make the user
            // wait on a network round-trip to see data they've already seen before. The cooldown
            // check inside PopulateWikiDetailsAsync silently refreshes it in the background and
            // updates the fields in place if anything changed. The "Fetching…" spinner is reserved
            // for the one case where there's nothing to show yet at all (first time for this page).
            var cachedWikiDetails = hasWikiPage ? compatService.GetCachedGameWikiDetails(entry) : null;
            if (cachedWikiDetails != null)
            {
                RenderWikiDetails(cachedWikiDetails);
                if (pnlWikiFetching != null) pnlWikiFetching.IsVisible = false;
            }
            else if (hasWikiPage)
            {
                if (pnlWikiFetching != null) pnlWikiFetching.IsVisible = true;
                StartWikiFetchingAnimation();
            }
            if (hasWikiPage) SafeFireAndForget.Run(() => PopulateWikiDetailsAsync(compatService, entry, hadCachedDetails: cachedWikiDetails != null), context: nameof(PopulateCompatibilitySidebar));
            pnlNotFound.IsVisible = false;
            pnlFound.IsVisible = true;

            var ellipseStatus = this.FindControl<Ellipse>("EllipseCompatStatus");
            var txtStatus = this.FindControl<TextBlock>("TxtCompatStatus");
            if (ellipseStatus != null && txtStatus != null)
            {
                var (brushKey, textKey, fallback) = entry.Status switch
                {
                    CompatibilityStatus.Compatible => ("BrSuccess", "TxtCompatSidebarStatusCompatible", "Compatible with OptiScaler"),
                    CompatibilityStatus.NotCompatible => ("BrError", "TxtCompatSidebarStatusNotCompatible", "Not compatible"),
                    CompatibilityStatus.SingleOsOnly => ("BrWarning", "TxtCompatSidebarStatusSingleOs", "Compatible (single OS only)"),
                    _ => ("BrTextSecondary", "TxtCompatSidebarStatusUnconfirmed", "Unconfirmed")
                };
                var brush = this.FindResource(brushKey) as IBrush;
                ellipseStatus.Fill = brush;
                txtStatus.Foreground = brush;
                txtStatus.Text = GetResourceString(textKey, fallback);
            }

            var pnlUpscalerSection = this.FindControl<StackPanel>("PnlUpscalerInputsSection");
            var pnlUpscalerBadges = this.FindControl<WrapPanel>("PnlUpscalerInputsBadges");
            if (pnlUpscalerSection != null && pnlUpscalerBadges != null)
            {
                pnlUpscalerBadges.Children.Clear();
                var inputs = entry.UpscalerInputs
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(s => s.Length > 0)
                    .ToList();

                pnlUpscalerSection.IsVisible = inputs.Count > 0;
                foreach (var input in inputs)
                {
                    pnlUpscalerBadges.Children.Add(BuildUpscalerInputBadge(input));
                }
            }

            var txtOptiPatcherIcon = this.FindControl<TextBlock>("TxtOptiPatcherIcon");
            var txtOptiPatcherStatus = this.FindControl<TextBlock>("TxtOptiPatcherStatus");
            if (txtOptiPatcherIcon != null && txtOptiPatcherStatus != null)
            {
                if (entry.OptiPatcherSupported)
                {
                    txtOptiPatcherIcon.Text = ""; // ic_fluent_checkmark_circle_20_regular
                    txtOptiPatcherIcon.Foreground = this.FindResource("BrSuccess") as IBrush;
                    txtOptiPatcherStatus.Text = GetResourceString("TxtCompatSidebarOptiPatcherYes", "Supported");
                    txtOptiPatcherStatus.Foreground = this.FindResource("BrTextPrimary") as IBrush;
                }
                else
                {
                    txtOptiPatcherIcon.Text = "";
                    txtOptiPatcherStatus.Text = GetResourceString("TxtCompatSidebarOptiPatcherNo", "Not required");
                    txtOptiPatcherStatus.Foreground = this.FindResource("BrTextSecondary") as IBrush;
                }
            }

            var pnlNotesSection = this.FindControl<StackPanel>("PnlCompatNotesSection");
            var txtNotes = this.FindControl<TextBlock>("TxtCompatNotes");
            if (pnlNotesSection != null && txtNotes != null)
            {
                var hasNotes = !string.IsNullOrWhiteSpace(entry.Notes);
                pnlNotesSection.IsVisible = hasNotes;
                txtNotes.Text = entry.Notes;
            }
        }

        /// <summary>
        /// Packs the remaining selectors left-to-right when OptiScaler supplies the legacy
        /// components itself. Older versions retain the full three-column layout.
        /// Panels wrap every <see cref="_optionColumns"/> (3, or 2 on narrow widths — see
        /// ManageGameWindow.Responsive.cs), which re-runs this with the last layout on change.
        /// </summary>
        private void UpdateOptionsLayout(bool useCompactLayout)
        {
            _lastOptionsCompactLayout = useCompactLayout;
            var cols = _optionColumns;

            var opti = this.FindControl<StackPanel>("PanelOptiScalerVersion");
            var extras = this.FindControl<StackPanel>("PanelExtrasVersion");
            var injection = this.FindControl<StackPanel>("PanelInjectionMethod");
            var patcher = this.FindControl<StackPanel>("PanelOptiPatcherVersion");
            var profile = this.FindControl<StackPanel>("PanelProfile");
            var frameGeneration = this.FindControl<StackPanel>("PanelFrameGeneration");
            var upscalingQuality = this.FindControl<StackPanel>("PanelUpscalingQuality");
            var outputUpscaler = this.FindControl<StackPanel>("PanelOutputUpscaler");
            var spoofingHost = this.FindControl<StackPanel>("PanelSpoofingHost");
            var injectionLabel = this.FindControl<StackPanel>("LblInjectionMethod");

            if (opti == null || extras == null || injection == null || patcher == null
                || profile == null || frameGeneration == null || upscalingQuality == null
                || outputUpscaler == null || spoofingHost == null)
                return;

            int optionRowCount;
            if (useCompactLayout)
            {
                // Opti / FSR4 / injection, then patcher / Output Upscaler / Quality, then Frame
                // Generation / Profile / Spoofing — exactly 9 panels: 3 rows at 3 columns, 5 at 2.
                var ordered = new List<StackPanel>
                {
                    opti, extras, injection, patcher, outputUpscaler, upscalingQuality,
                    frameGeneration, profile, spoofingHost,
                };
                for (var i = 0; i < ordered.Count; i++)
                {
                    Grid.SetRow(ordered[i], i / cols);
                    Grid.SetColumn(ordered[i], i % cols);
                }
                optionRowCount = (ordered.Count + cols - 1) / cols;
            }
            else
            {
                // Fakenvapi and/or NukemFG selectors are visible (pre-0.9/Custom OptiScaler builds),
                // which is one or two extra panels than the compact case has room for in 3 rows (up
                // to 11 total incl. Spoofing). Lay them out in a fixed logical order instead of
                // hand-picking (row, col) per panel — wrap to a new row every 3.
                var fakenvapiPanel = this.FindControl<StackPanel>("PanelFakenvapiVersion");
                var nukemFGPanel = this.FindControl<StackPanel>("PanelNukemFGVersion");
                var ordered = new List<StackPanel> { opti, extras };
                if (fakenvapiPanel is { IsVisible: true }) ordered.Add(fakenvapiPanel);
                ordered.Add(injection);
                ordered.Add(patcher);
                if (nukemFGPanel is { IsVisible: true }) ordered.Add(nukemFGPanel);
                ordered.Add(profile);
                ordered.Add(frameGeneration);
                ordered.Add(upscalingQuality);
                ordered.Add(outputUpscaler);
                ordered.Add(spoofingHost);

                for (var i = 0; i < ordered.Count; i++)
                {
                    Grid.SetRow(ordered[i], i / cols);
                    Grid.SetColumn(ordered[i], i % cols);
                }
                optionRowCount = (ordered.Count + cols - 1) / cols;
            }

            var optionsGrid = this.FindControl<Grid>("GridInstallOptions");
            var experimentalZone = this.FindControl<Grid>("GridExperimentalZone");
            var uninstallBtn = this.FindControl<Button>("BtnUninstall");

            int nextRow = optionRowCount;
            bool isExperimentalVisible = experimentalZone is { IsVisible: true };

            if (experimentalZone != null)
            {
                Grid.SetRow(experimentalZone, nextRow);
                Grid.SetColumn(experimentalZone, 0);
                Grid.SetColumnSpan(experimentalZone, cols);
                if (isExperimentalVisible)
                    nextRow++;
            }

            if (uninstallBtn != null)
            {
                Grid.SetRow(uninstallBtn, nextRow);
                Grid.SetColumn(uninstallBtn, cols - 1);
                nextRow++;
            }

            if (optionsGrid != null)
            {
                optionsGrid.RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("Auto", nextRow)));
            }

            // Pushes the injection combo down to line up with the Opti/FSR4 combos (which have a tab
            // row above them) — only when it actually shares their row.
            if (injectionLabel != null)
                injectionLabel.Margin = useCompactLayout && cols == 3 ? new Thickness(0, 32, 0, 0) : default;
        }

        /// <summary>Everything between the window's height and that shared row: RootPanel's
        /// margin top and bottom, plus the card Border's edges (26 floating, 0 filling the screen).</summary>
        private double RootPanelChrome =>
            (this.FindControl<Panel>("RootPanel")?.Margin is { } m ? m.Top + m.Bottom : 0)
            + (this.FindControl<Border>("BdManageFrame")?.BorderThickness is { } b ? b.Top + b.Bottom : 0);

        private double _appliedCompatSidebarCap = double.NaN;

        /// <summary>
        /// Caps the Recommended Config sidebar so the window's height is decided by the settings
        /// column — which ends at the Folder Cleanup / Install action row — instead of by whichever
        /// game happens to have the most compat notes. The root layout is a single-row Grid, so the
        /// SizeToContent height is simply the tallest of the three columns; without this cap the
        /// sidebar wins that contest and stretches the whole window. Capped, it scrolls internally
        /// instead (its ScrollViewer already has VerticalScrollBarVisibility="Auto").
        ///
        /// Reads DesiredSize, not Bounds: DesiredSize is the measure-phase result, i.e. the column's
        /// own natural height, and does not depend on the sidebar. Bounds is the arrange result,
        /// stretched to the shared row height, which would make this circular.
        /// </summary>
        private void ApplyCompatSidebarCap()
        {
            var sidebar = this.FindControl<Border>("PnlCompatSidebar");
            var mainContent = this.FindControl<Grid>("GridMainContent");
            if (sidebar == null || mainContent == null) return;

            var mainNatural = mainContent.DesiredSize.Height;
            if (mainNatural <= 0) return; // no layout pass yet

            // MinHeight decides the window's height on its own for a game with little to show, and
            // the columns stretch to fill it — so the sidebar gets that height too, rather than
            // scrolling with empty window beside it.
            var available = Math.Max(mainNatural, MinHeight - RootPanelChrome);

            // MaxHeight is what WindowScreenFitHelper set from the screen this window opened on.
            if (!double.IsNaN(MaxHeight) && !double.IsInfinity(MaxHeight))
                available = Math.Min(available, MaxHeight - RootPanelChrome);

            // Filling the screen, the window's height is fixed rather than content-sized: the
            // sidebar gets the full height like the other columns.
            if (_fillsScreen && ClientSize.Height > 0)
                available = ClientSize.Height - RootPanelChrome;

            // The sidebar's own top+bottom margin sits outside its MaxHeight but still counts
            // towards the row height it shares with the other columns (tighter on small screens).
            var cap = available - (sidebar.Margin.Top + sidebar.Margin.Bottom);

            // Also the loop guard: assigning MaxHeight schedules another layout pass, which calls
            // straight back in here.
            if (Math.Abs(cap - _appliedCompatSidebarCap) < 1) return;
            _appliedCompatSidebarCap = cap;
            sidebar.MaxHeight = cap;
        }

        // ── Recommended Config sidebar collapse ──────────────────────────────────
        // The sidebar's Width drives the outer Grid's Auto-sized 3rd column directly (see XAML
        // comment), so animating it reclaims the space instead of just hiding content behind a
        // fixed-width column. Starts expanded every time the window opens (collapsed on small
        // screens — see InitializeResponsiveLayout) — no persisted state.
        private void SetupCompatSidebarToggle()
        {
            var sidebar = this.FindControl<Border>("PnlCompatSidebar");
            var scrollViewer = this.FindControl<ScrollViewer>("ScrollCompatSidebar");
            var titleText = this.FindControl<TextBlock>("TxtCompatSidebarTitleText");
            var collapsedLinks = this.FindControl<StackPanel>("PnlCompatSidebarCollapsedLinks");
            if (sidebar == null) return;

            var duration = AnimationHelper.GetPanelAnimationDuration();
            sidebar.Transitions = new Avalonia.Animation.Transitions
            {
                new Avalonia.Animation.DoubleTransition
                {
                    Property = Border.WidthProperty,
                    Duration = duration,
                    Easing = new Avalonia.Animation.Easings.CubicEaseOut()
                }
            };

            // The content (wrapped notes, badge WrapPanels) reflows on every frame while the
            // sidebar's width animates, which looks like a squished, re-shuffling mess mid-expand.
            // Fading it in — kept invisible via Opacity until the width settles, then faded — hides
            // that reflow entirely instead of trying to prevent it.
            if (scrollViewer != null)
            {
                scrollViewer.Transitions = new Avalonia.Animation.Transitions
                {
                    new Avalonia.Animation.DoubleTransition
                    {
                        Property = Visual.OpacityProperty,
                        Duration = duration,
                        Easing = new Avalonia.Animation.Easings.CubicEaseOut()
                    }
                };
            }

            if (titleText != null)
            {
                titleText.Transitions = new Avalonia.Animation.Transitions
                {
                    new Avalonia.Animation.DoubleTransition
                    {
                        Property = Visual.OpacityProperty,
                        Duration = duration,
                        Easing = new Avalonia.Animation.Easings.CubicEaseOut()
                    }
                };
            }

            if (collapsedLinks != null)
            {
                collapsedLinks.Transitions = new Avalonia.Animation.Transitions
                {
                    new Avalonia.Animation.DoubleTransition
                    {
                        Property = Visual.OpacityProperty,
                        Duration = duration,
                        Easing = new Avalonia.Animation.Easings.CubicEaseOut()
                    }
                };
            }

            // The clipboard icon "flies" between sitting beside the title (expanded) and merging
            // into the toggle button next to the arrow (collapsed) — fade + slide + scale on both
            // copies, timed together so it reads as one icon travelling rather than two swapping.
            var titleIcon = this.FindControl<TextBlock>("TxtCompatSidebarClipboardIcon");
            var btnIcon = this.FindControl<TextBlock>("TxtCompatSidebarBtnClipboardIcon");
            foreach (var icon in new[] { titleIcon, btnIcon })
            {
                if (icon == null) continue;
                icon.Transitions = new Avalonia.Animation.Transitions
                {
                    new Avalonia.Animation.DoubleTransition
                    {
                        Property = Visual.OpacityProperty,
                        Duration = duration,
                        Easing = new Avalonia.Animation.Easings.CubicEaseOut()
                    },
                    new Avalonia.Animation.TransformOperationsTransition
                    {
                        Property = Visual.RenderTransformProperty,
                        Duration = duration,
                        Easing = new Avalonia.Animation.Easings.CubicEaseOut()
                    }
                };
            }
        }

        private async void BtnToggleCompatSidebar_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                var sidebar = this.FindControl<Border>("PnlCompatSidebar");
                var header = this.FindControl<Grid>("PnlCompatSidebarHeader");
                var titleText = this.FindControl<TextBlock>("TxtCompatSidebarTitleText");
                var scrollViewer = this.FindControl<ScrollViewer>("ScrollCompatSidebar");
                var toggleBtn = this.FindControl<Button>("BtnToggleCompatSidebar");
                var toggleIcon = this.FindControl<TextBlock>("TxtCompatSidebarToggleIcon");
                var titleIcon = this.FindControl<TextBlock>("TxtCompatSidebarClipboardIcon");
                var btnIcon = this.FindControl<TextBlock>("TxtCompatSidebarBtnClipboardIcon");
                var collapsedLinks = this.FindControl<StackPanel>("PnlCompatSidebarCollapsedLinks");
                if (sidebar == null) return;

                var toggleVersion = ++_compatSidebarToggleVersion;
                _compatSidebarCollapsed = !_compatSidebarCollapsed;

                if (toggleIcon != null) toggleIcon.Text = _compatSidebarCollapsed ? "›" : "‹";
                if (toggleBtn != null)
                {
                    var toggleLabel = GetResourceString(
                        _compatSidebarCollapsed ? "TxtCompatSidebarExpand" : "TxtCompatSidebarCollapse",
                        _compatSidebarCollapsed ? "Expand sidebar" : "Collapse sidebar");
                    ToolTip.SetTip(toggleBtn, toggleLabel);
                    AutomationProperties.SetName(toggleBtn, toggleLabel);
                }

                if (_compatSidebarCollapsed)
                {
                    // Hide content immediately — no fade needed on the way out, only the reflow while
                    // expanding looks bad.
                    if (titleText != null) { titleText.Opacity = 0; titleText.IsVisible = false; }
                    if (scrollViewer != null) { scrollViewer.Opacity = 0; scrollViewer.IsVisible = false; }
                    sidebar.Width = CompatSidebarCollapsedWidth;

                    // The title column ("*") still claims its layout share even with the title
                    // hidden, so the Auto-sized button column sits pinned to the right edge — make
                    // the button span both columns and center itself so it lands mid-rail instead.
                    if (header != null) header.Margin = new Thickness(0, 14, 0, 10);
                    if (toggleBtn != null)
                    {
                        Grid.SetColumn(toggleBtn, 0);
                        Grid.SetColumnSpan(toggleBtn, 2);
                        toggleBtn.HorizontalAlignment = HorizontalAlignment.Center;
                    }

                    // Merge: the title's clipboard icon shrinks/fades toward the button while the
                    // button's own copy grows/fades in to take its place, reading as one icon
                    // travelling into the button rather than two icons swapping.
                    if (titleIcon != null)
                    {
                        titleIcon.Opacity = 0;
                        titleIcon.RenderTransform = TransformOperations.Parse("translateX(14px) scale(0.5)");
                    }
                    if (btnIcon != null)
                    {
                        btnIcon.IsVisible = true;
                        btnIcon.Opacity = 1;
                        btnIcon.RenderTransform = TransformOperations.Parse("translateX(0px) scale(1)");
                    }

                    // Same reveal-after-settle treatment as the title text on expand: the collapsed
                    // rail's own quick-link icons only get their fade-in once the width has actually
                    // reached CompatSidebarCollapsedWidth, instead of getting wipe-revealed mid-shrink.
                    if (collapsedLinks != null)
                    {
                        await Task.Delay(AnimationHelper.GetPanelAnimationDuration());
                        if (toggleVersion != _compatSidebarToggleVersion) return;
                        collapsedLinks.IsVisible = true;
                        collapsedLinks.Opacity = 1;
                    }
                }
                else
                {
                    if (collapsedLinks != null) { collapsedLinks.Opacity = 0; collapsedLinks.IsVisible = false; }
                    sidebar.Width = CompatSidebarExpandedWidth;

                    if (header != null) header.Margin = new Thickness(16, 14, 10, 10);
                    if (toggleBtn != null)
                    {
                        Grid.SetColumn(toggleBtn, 1);
                        Grid.SetColumnSpan(toggleBtn, 1);
                        toggleBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
                    }

                    // Reverse the merge: the button's icon shrinks/fades back out while the title's
                    // copy grows/fades back in beside the title text.
                    if (titleIcon != null)
                    {
                        titleIcon.Opacity = 1;
                        titleIcon.RenderTransform = TransformOperations.Parse("translateX(0px) scale(1)");
                    }
                    if (btnIcon != null)
                    {
                        btnIcon.Opacity = 0;
                        btnIcon.RenderTransform = TransformOperations.Parse("translateX(-14px) scale(0.5)");
                    }

                    // Keep the content out of layout (IsVisible=false, not just Opacity=0) for the
                    // whole width animation — a narrow in-between width forces the wrapped text/badges
                    // to reflow much taller, and since it's still SizeToContent="Height", the whole
                    // window would visibly stretch and snap back as that transient reflow happens.
                    // Only bringing it into layout once the width has actually settled avoids that.
                    if (scrollViewer != null || btnIcon != null || titleText != null)
                    {
                        await Task.Delay(AnimationHelper.GetPanelAnimationDuration());
                        if (toggleVersion != _compatSidebarToggleVersion) return;
                        if (scrollViewer != null)
                        {
                            scrollViewer.IsVisible = true;
                            scrollViewer.Opacity = 1;
                        }
                        // Only reveal the title once the rail has reached full width — showing it
                        // earlier let it get wipe-revealed by the still-animating clip, looking like
                        // it slid in from the right over the button instead of fading in cleanly.
                        if (titleText != null)
                        {
                            titleText.IsVisible = true;
                            titleText.Opacity = 1;
                        }
                        // Only pull it out of layout once it's fully faded out, so the button
                        // smoothly shrinks back down to just the arrow instead of snapping.
                        if (btnIcon != null) btnIcon.IsVisible = false;
                    }
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnToggleCompatSidebar_Click));
            }
        }

        private void SetupFrameGenerationButton()
        {
            // AppliedAtUtc is only ever stamped by GameInstallationService.ApplyFrameGenerationSettings,
            // i.e. once this game's .ini has actually been patched with it. Until then, this is just a
            // preview of "what would install" and must keep tracking the current app-wide default —
            // otherwise merely opening Manage once (with no default configured yet) permanently freezes
            // the game on the built-in Disabled/Auto, ignoring any default set afterwards. Also re-derive
            // whenever OptiScaler itself isn't installed any more: the .ini that stamp was written to is
            // gone (uninstalled since), so a stale AppliedAtUtc from a previous install must not keep
            // freezing the preview on whatever was configured back then.
            if (_game.FrameGenerationSettings == null || _game.FrameGenerationSettings.AppliedAtUtc == null || !_game.IsOptiscalerInstalled)
            {
                // A game that has never had FG actually applied starts from the app-wide default set in
                // Manage Default Versions (cloned, so this window stamping AppliedAtUtc on it later
                // doesn't mutate the shared default object), falling back to the built-in Disabled/Auto.
                var defaultFg = AppServices.Components.Config.DefaultFrameGenerationSettings;
                _game.FrameGenerationSettings = defaultFg != null
                    ? new GameFrameGenerationSettings
                    {
                        Route = defaultFg.Route,
                        Output = defaultFg.Output,
                        MultiFrameMode = defaultFg.MultiFrameMode,
                        AdvancedMode = defaultFg.AdvancedMode,
                        DynamicTargetFps = defaultFg.DynamicTargetFps,
                        NvngxReplacement = defaultFg.NvngxReplacement,
                        DlssEnablerVersion = defaultFg.DlssEnablerVersion
                    }
                    : new GameFrameGenerationSettings
                    {
                        Route = FrameGenerationRoute.Disabled,
                        Output = FrameGenerationOutput.Auto,
                        MultiFrameMode = MultiFrameGenerationMode.Auto
                    };
            }
            UpdateFrameGenerationSummary();
        }

        private void SetupUpscalingQualitySelector()
        {
            // Same AppliedAtUtc reasoning as SetupFrameGenerationButton (including the
            // !IsOptiscalerInstalled re-derive): keep tracking the current default until this game has
            // actually had a quality override written to its .ini.
            if (_game.UpscalingQualitySettings == null || _game.UpscalingQualitySettings.AppliedAtUtc == null || !_game.IsOptiscalerInstalled)
            {
                var config = AppServices.Components.Config;
                _game.UpscalingQualitySettings = new GameUpscalingQualitySettings
                {
                    Preset = config.DefaultUpscalingQualityPreset ?? UpscalingQualityPreset.GameControlled,
                    CustomRatio = config.DefaultUpscalingCustomRatio ?? 1.5
                };
            }
            PopulateUpscalingQualitySelector(_game.UpscalingQualitySettings.Preset);
        }

        private void PopulateUpscalingQualitySelector(UpscalingQualityPreset selected)
        {
            var combo = this.FindControl<ComboBox>("CmbUpscalingQuality");
            if (combo == null) return;

            _isUpdatingUpscalingQuality = true;
            try
            {
                combo.Items.Clear();
                AddUpscalingQualityItem(combo, GetResourceString("TxtQualityGameControlled", "Game controlled"), UpscalingQualityPreset.GameControlled, isSentinel: true);
                AddUpscalingQualityItem(combo, "Native AA", UpscalingQualityPreset.NativeAa);
                AddUpscalingQualityItem(combo, "Ultra Quality", UpscalingQualityPreset.UltraQuality);
                AddUpscalingQualityItem(combo, "Quality", UpscalingQualityPreset.Quality);
                AddUpscalingQualityItem(combo, "Balanced", UpscalingQualityPreset.Balanced);
                AddUpscalingQualityItem(combo, "Performance", UpscalingQualityPreset.Performance);
                AddUpscalingQualityItem(combo, "Ultra Performance", UpscalingQualityPreset.UltraPerformance);
                var fontIcons = this.FindResource("FontIcons") as FontFamily;
                combo.Items.Add(ComboActionItemHelper.Build(this, GetResourceString("TxtCustom", "Custom"),
                    UpscalingQualityPreset.Custom, glyph: "", glyphFontFamily: fontIcons));

                for (var index = 0; index < combo.Items.Count; index++)
                {
                    if (combo.Items[index] is ComboBoxItem item && item.Tag is UpscalingQualityPreset preset && preset == selected)
                    {
                        combo.SelectedIndex = index;
                        return;
                    }
                }
                combo.SelectedIndex = 0;
            }
            finally
            {
                _isUpdatingUpscalingQuality = false;
            }
        }

        internal static void AddUpscalingQualityItem(ComboBox combo, string label, UpscalingQualityPreset preset, bool isSentinel = false)
        {
            var item = new ComboBoxItem { Content = label, Tag = preset };
            if (isSentinel) item.Classes.Add("SentinelOption");
            combo.Items.Add(item);
        }

        private void SelectUpscalingQualityPreset(UpscalingQualityPreset selected)
        {
            var combo = this.FindControl<ComboBox>("CmbUpscalingQuality");
            if (combo == null) return;

            _isUpdatingUpscalingQuality = true;
            try
            {
                for (var index = 0; index < combo.Items.Count; index++)
                {
                    if (combo.Items[index] is ComboBoxItem item
                        && item.Tag is UpscalingQualityPreset preset
                        && preset == selected)
                    {
                        combo.SelectedIndex = index;
                        return;
                    }
                }
            }
            finally
            {
                _isUpdatingUpscalingQuality = false;
            }
        }

        private async void CmbUpscalingQuality_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (_isUpdatingUpscalingQuality || sender is not ComboBox combo
                    || combo.SelectedItem is not ComboBoxItem item
                    || item.Tag is not UpscalingQualityPreset selected)
                    return;

                if (selected == UpscalingQualityPreset.Custom)
                    _qualityCustomHandledForOpen = true;
                await ApplyUpscalingQualitySelectionAsync(selected);
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(CmbUpscalingQuality_SelectionChanged));
            }
        }

        private void CmbUpscalingQuality_DropDownOpened(object? sender, EventArgs e)
            => _qualityCustomHandledForOpen = false;

        private async void CmbUpscalingQuality_DropDownClosed(object? sender, EventArgs e)
        {
            try
            {
                if (_isUpdatingUpscalingQuality || _qualityCustomHandledForOpen
                    || sender is not ComboBox combo
                    || combo.SelectedItem is not ComboBoxItem item
                    || item.Tag is not UpscalingQualityPreset.Custom)
                    return;

                _qualityCustomHandledForOpen = true;
                await ApplyUpscalingQualitySelectionAsync(UpscalingQualityPreset.Custom);
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(CmbUpscalingQuality_DropDownClosed));
            }
        }

        private async Task ApplyUpscalingQualitySelectionAsync(UpscalingQualityPreset selected)
        {

            var previous = _game.UpscalingQualitySettings ?? new GameUpscalingQualitySettings();
            var previousPreset = previous.Preset;
            var customRatio = previous.CustomRatio;

            if (selected == UpscalingQualityPreset.Custom)
            {
                var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
                var outputResolution = screen == null
                    ? new PixelSize(2560, 1440)
                    : new PixelSize(screen.Bounds.Width, screen.Bounds.Height);
                var dialog = new UpscalingQualityCustomWindow(this, customRatio, outputResolution);
                var result = await dialog.ShowDialog<double?>(this);
                if (result == null)
                {
                    SelectUpscalingQualityPreset(previousPreset);
                    return;
                }
                customRatio = result.Value;
            }

            // Staged only — applied to disk when the user explicitly hits Install/Update.
            _game.UpscalingQualitySettings = new GameUpscalingQualitySettings
            {
                Preset = selected,
                CustomRatio = customRatio,
                AppliedAtUtc = previous.AppliedAtUtc
            };

            RefreshInstallActionAvailability();
        }

        private void SetupOutputUpscalerSelector()
        {
            // Same AppliedAtUtc reasoning as SetupFrameGenerationButton (including the
            // !IsOptiscalerInstalled re-derive): keep tracking the current default until this game has
            // actually had an output-upscaler override written to its .ini.
            if (_game.OutputUpscalerSettings == null || _game.OutputUpscalerSettings.AppliedAtUtc == null || !_game.IsOptiscalerInstalled)
            {
                var backend = AppServices.Components.Config.DefaultOutputUpscalerBackend ?? OutputUpscalerBackend.Default;
                _game.OutputUpscalerSettings = new GameOutputUpscalerSettings { Backend = backend };
            }
            PopulateOutputUpscalerSelector(_game.OutputUpscalerSettings.Backend);
        }

        private void PopulateOutputUpscalerSelector(OutputUpscalerBackend selected)
        {
            var combo = this.FindControl<ComboBox>("CmbOutputUpscaler");
            if (combo == null) return;

            _isUpdatingOutputUpscaler = true;
            try
            {
                combo.Items.Clear();
                AddOutputUpscalerItem(combo, GetResourceString("TxtOutputUpscalerDefault", "Default"), OutputUpscalerBackend.Default, isSentinel: true);
                AddOutputUpscalerItem(combo, "FSR 2", OutputUpscalerBackend.Fsr2);
                AddOutputUpscalerItem(combo, "FSR 3", OutputUpscalerBackend.Fsr3);
                AddOutputUpscalerItem(combo, "FSR 4", OutputUpscalerBackend.Fsr4);
                AddOutputUpscalerItem(combo, "XeSS", OutputUpscalerBackend.XeSS);
                AddOutputUpscalerItem(combo, "DLSS", OutputUpscalerBackend.Dlss);

                for (var index = 0; index < combo.Items.Count; index++)
                {
                    if (combo.Items[index] is ComboBoxItem item && item.Tag is OutputUpscalerBackend backend && backend == selected)
                    {
                        combo.SelectedIndex = index;
                        return;
                    }
                }
                combo.SelectedIndex = 0;
            }
            finally
            {
                _isUpdatingOutputUpscaler = false;
            }
        }

        internal static void AddOutputUpscalerItem(ComboBox combo, string label, OutputUpscalerBackend backend, bool isSentinel = false)
        {
            var item = new ComboBoxItem { Content = label, Tag = backend };
            if (isSentinel) item.Classes.Add("SentinelOption");
            combo.Items.Add(item);
        }

        private void CmbOutputUpscaler_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_isUpdatingOutputUpscaler || sender is not ComboBox combo
                || combo.SelectedItem is not ComboBoxItem item
                || item.Tag is not OutputUpscalerBackend selected)
                return;

            // Staged only — applied to disk when the user explicitly hits Install/Update.
            _game.OutputUpscalerSettings = new GameOutputUpscalerSettings
            {
                Backend = selected,
                AppliedAtUtc = _game.OutputUpscalerSettings?.AppliedAtUtc
            };

            RefreshInstallActionAvailability();
        }

        private async void BtnFrameGeneration_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var componentService = AppServices.Components;
                    var gpu = GpuSelectionHelper.GetPreferredGpu(_gpuService, componentService.Config.DefaultGpuId);
                    var dialog = new FrameGenerationSettingsWindow(this, _game, gpu);
                    var settings = await dialog.ShowDialog<GameFrameGenerationSettings?>(this);
                    if (_isControllerModeActive)
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            this.FindControl<Button>("BtnFrameGeneration")?.Focus(NavigationMethod.Directional);
                        }, DispatcherPriority.Input);
                    }
                    if (settings == null) return;

                    _game.FrameGenerationSettings = settings;
                    UpdateFrameGenerationSummary();

                    var needsNightly = settings.Route != FrameGenerationRoute.Disabled &&
                        settings.Output == FrameGenerationOutput.DlssG &&
                        settings.NvngxReplacement is FrameGenerationNvngxReplacement.Arturs or FrameGenerationNvngxReplacement.Combo;
                    if (needsNightly && !CurrentlySelectedOptiScalerVersionSupportsNvngxReplacement())
                    {
                        if (string.IsNullOrEmpty(_optiVersionBeforeAutoNightlySwitch))
                        {
                            _optiVersionBeforeAutoNightlySwitch = (this.FindControl<ComboBox>("CmbOptiVersion")?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                            _optiBetaBeforeAutoNightlySwitch = _optiShowingBeta;
                            _optiCustomBeforeAutoNightlySwitch = _optiShowingCustom;
                        }
                        _optiShowingNightly = true;
                        _optiShowingBeta = false;
                        _optiShowingCustom = false;
                        UpdateOptiChannelButtons();
                        if (_cachedComponentService != null)
                            PopulateOptiVersionCombo(_cachedComponentService);
                        await ShowToastAsync(GetResourceString("TxtMfgRequiresNightlyToast",
                            "MFG with DLSS Enabler requires a Nightly OptiScaler version — switched automatically."));
                    }
                    else if (!needsNightly && !string.IsNullOrEmpty(_optiVersionBeforeAutoNightlySwitch))
                    {
                        _optiShowingBeta = _optiBetaBeforeAutoNightlySwitch;
                        _optiShowingCustom = _optiCustomBeforeAutoNightlySwitch;
                        _optiShowingNightly = !_optiShowingBeta && !_optiShowingCustom;
                        UpdateOptiChannelButtons();
                        if (_cachedComponentService != null)
                            PopulateOptiVersionCombo(_cachedComponentService);
                        SelectOptiVersion(_optiVersionBeforeAutoNightlySwitch);
                        _optiVersionBeforeAutoNightlySwitch = null;
                    }

                    // Staged only — applied to disk when the user explicitly hits Install/Update.
                    RefreshInstallActionAvailability();
                }
                catch (Exception ex)
                {
                    await new ConfirmDialog(this, GetResourceString("TxtFrameGeneration", "Frame Generation"),
                        UserErrorFormatter.Format(GetResourceString("TxtFrameGenApplyErrorFormat", "Could not apply frame generation configuration:\n{0}"), ex))
                        .ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnFrameGeneration_Click));
            }
        }

        private void UpdateFrameGenerationSummary()
        {
            var button = this.FindControl<Button>("BtnFrameGeneration");
            var selection = this.FindControl<TextBlock>("TxtFrameGenerationSelection");
            var settings = _game.FrameGenerationSettings;
            if (button == null || selection == null || settings == null) return;

            var route = settings.Route == FrameGenerationRoute.Auto
                ? GetResourceString("TxtFgRouteAuto", "Auto")
                : GetFrameGenerationRouteSummary(settings.Route);
            var output = GetFrameGenerationOutputSummary(settings.Output);
            var multiplier = settings.MultiFrameMode == MultiFrameGenerationMode.Auto
                ? "Auto"
                : settings.MultiFrameMode.ToString().Replace("X", "x");
            selection.Text = settings.Route == FrameGenerationRoute.Disabled ? route : $"{output} {multiplier}";
            ToolTip.SetTip(button, settings.Route == FrameGenerationRoute.Disabled
                ? route
                : $"{route} → {output} · {multiplier}");
        }

        private string GetFrameGenerationRouteSummary(FrameGenerationRoute route) => route switch
        {
            FrameGenerationRoute.Disabled => GetResourceString("TxtFgRouteDisabled", "Disabled"),
            FrameGenerationRoute.DlssGStreamline => GetResourceString("TxtFgRouteDlssStreamline", "DLSS-G via Streamline"),
            FrameGenerationRoute.Nukem => GetResourceString("TxtFgRouteNukem", "Nukem DLSS-G → FSR3"),
            FrameGenerationRoute.Fsr31Native => GetResourceString("TxtFgRouteFsr31", "Native FSR 3.1 FG"),
            FrameGenerationRoute.Fsr30Native => GetResourceString("TxtFgRouteFsr30", "Native FSR 3.0 FG"),
            FrameGenerationRoute.OptiFg => GetResourceString("TxtFgRouteOptiFg", "OptiFG (experimental)"),
            _ => route.ToString()
        };

        private static string GetFrameGenerationOutputSummary(FrameGenerationOutput output) => output switch
        {
            FrameGenerationOutput.Auto => "Auto",
            FrameGenerationOutput.FsrFg => "FSR FG",
            FrameGenerationOutput.XeFg => "Intel XeFG",
            FrameGenerationOutput.Nukem => "Nukem FSR3 FG",
            FrameGenerationOutput.DlssG => "DLSS-G",
            FrameGenerationOutput.DlssGWithNvngx => "DLSS-G + NvNGX",
            _ => output.ToString()
        };

        private void ShowCompatibilityListFetchingState()
        {
            this.FindControl<StackPanel>("PnlCompatFound")!.IsVisible = false;
            this.FindControl<StackPanel>("PnlCompatNotFound")!.IsVisible = false;
            this.FindControl<Border>("PnlCompatFetching")!.IsVisible = true;

            if (_isWaitingForCompatibilityRefresh) return;

            _isWaitingForCompatibilityRefresh = true;
            _viewServices.CompatibilityList.RefreshCompleted += CompatibilityListService_RefreshCompleted;

            // The refresh can finish between the state check above and event subscription.
            // Re-run the lookup in that case instead of leaving the loading card visible.
            if (!_viewServices.CompatibilityList.IsRefreshInProgress)
                CompatibilityListService_RefreshCompleted(null, EventArgs.Empty);
        }

        private void CompatibilityListService_RefreshCompleted(object? sender, EventArgs e)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed) return;
                StopWaitingForCompatibilityRefresh();
                PopulateCompatibilitySidebar();
            });
        }

        private void StopWaitingForCompatibilityRefresh()
        {
            if (!_isWaitingForCompatibilityRefresh) return;
            _viewServices.CompatibilityList.RefreshCompleted -= CompatibilityListService_RefreshCompleted;
            _isWaitingForCompatibilityRefresh = false;
        }

        /// <summary>
        /// Lazily fetches the game's individual wiki page (only while this window is open, for
        /// this one game - never for the whole library) and (re)fills the fields from RenderWikiDetails.
        /// When <paramref name="hadCachedDetails"/> is true, the caller already rendered a cached
        /// result before calling this — GetGameWikiDetailsAsync's own 24h cooldown means this call
        /// silently returns that same cached value most of the time (no network, no visible change),
        /// and only re-renders with something new on the rare call where the cooldown had expired.
        /// The "Fetching…" spinner is only touched when there was nothing cached to show up front.
        /// </summary>
        private async Task PopulateWikiDetailsAsync(CompatibilityListService compatService, CompatibilityListEntry entry, bool hadCachedDetails)
        {
            if (string.IsNullOrEmpty(entry.WikiPageSlug)) return;

            try
            {
                var details = await compatService.GetGameWikiDetailsAsync(entry);

                // The user may have closed the window or navigated elsewhere while this awaited, or
                // (in theory) the compat entry could no longer be the one this fetch was started for.
                if (details == null || _compatEntry != entry) return;

                RenderWikiDetails(details);
            }
            finally
            {
                if (!hadCachedDetails)
                {
                    // Runs whether the fetch succeeded, found nothing, or failed - the "Fetching..."
                    // card and its animation must never get stuck on screen.
                    StopWikiFetchingAnimation();
                    var pnlWikiFetching = this.FindControl<Border>("PnlWikiFetching");
                    if (pnlWikiFetching != null) pnlWikiFetching.IsVisible = false;
                }
            }
        }

        /// <summary>
        /// Fills the wiki-details fields (injection method, FG Inputs, Known Issues count) from an
        /// already-resolved GameWikiDetails — either a cached value shown immediately, or a fresh
        /// one from PopulateWikiDetailsAsync's background check. Last Tested Version and Upscaler
        /// Inputs are parsed too (see CompatibilityListService.ParseGameWikiPage) but deliberately
        /// not shown here - the latter would just duplicate the Compatibility List's own Upscaler
        /// Inputs section above.
        /// </summary>
        private void RenderWikiDetails(GameWikiDetails details)
        {
            if (!_injectionMethodAutoSelected && !_injectionMethodPinnedByConfig)
            {
                _injectionMethodAutoSelected = true;
                ApplySuggestedInjectionMethod(details.Filename);
            }

            _wikiPageUrl = string.IsNullOrEmpty(details.PageUrl) ? null : details.PageUrl;
            var btnGameWikiLink = this.FindControl<Button>("BtnGameWikiLink");
            if (btnGameWikiLink != null) btnGameWikiLink.IsVisible = _wikiPageUrl != null;

            var pnlWikiDetails = this.FindControl<StackPanel>("PnlWikiDetailsSection");
            if (pnlWikiDetails == null) return;

            SetWikiBadgeRow("RowWikiFilename", "PnlWikiFilenameBadges", details.Filename);
            SetWikiBadgeRow("RowWikiFgInputs", "PnlWikiFgInputsBadges", details.FgInputs);

            var txtKnownIssues = this.FindControl<TextBlock>("TxtWikiKnownIssues");
            if (txtKnownIssues != null)
            {
                txtKnownIssues.IsVisible = details.KnownIssuesCount > 0;
                if (details.KnownIssuesCount > 0)
                {
                    var format = GetResourceString("TxtCompatSidebarWikiKnownIssues", "⚠ {0} known issue(s) reported — see the wiki page for details.");
                    txtKnownIssues.Text = string.Format(format, details.KnownIssuesCount);
                }
            }

            bool hasAnyField = !string.IsNullOrWhiteSpace(details.Filename) || !string.IsNullOrWhiteSpace(details.FgInputs);
            pnlWikiDetails.IsVisible = hasAnyField || details.KnownIssuesCount > 0;
        }

        /// <summary>
        /// Pre-selects CmbInjectionMethod from the wiki page's "Filename" field: one name listed →
        /// use it; several → prefer dxgi.dll if it's among them, otherwise the first one listed;
        /// none listed, or the resolved name isn't one of CmbInjectionMethod's known options →
        /// fall back to dxgi.dll. Only ever called once per window (see _injectionMethodAutoSelected)
        /// so it never fights a selection the user has since made by hand.
        /// </summary>
        private void ApplySuggestedInjectionMethod(string wikiFilenameField)
        {
            var cmbInjectionMethod = this.FindControl<ComboBox>("CmbInjectionMethod");
            if (cmbInjectionMethod == null) return;

            var candidates = (wikiFilenameField ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(s => s.Length > 0)
                .ToList();

            string? target = candidates.Count switch
            {
                0 => null,
                1 => candidates[0],
                _ => candidates.FirstOrDefault(c => string.Equals(c, "dxgi.dll", StringComparison.OrdinalIgnoreCase))
                     ?? candidates[0]
            };

            var resolved = target != null && KnownInjectionDllNames.Contains(target, StringComparer.OrdinalIgnoreCase)
                ? target
                : "dxgi.dll";

            for (int i = 0; i < cmbInjectionMethod.Items.Count; i++)
            {
                if (cmbInjectionMethod.Items[i] is ComboBoxItem item &&
                    string.Equals(item.Tag?.ToString(), resolved, StringComparison.OrdinalIgnoreCase))
                {
                    cmbInjectionMethod.SelectedIndex = i;
                    return;
                }
            }
        }

        private void StartWikiFetchingAnimation()
        {
            var dot1 = this.FindControl<Ellipse>("WikiFetchDot1")?.RenderTransform as TranslateTransform;
            var dot2 = this.FindControl<Ellipse>("WikiFetchDot2")?.RenderTransform as TranslateTransform;
            var dot3 = this.FindControl<Ellipse>("WikiFetchDot3")?.RenderTransform as TranslateTransform;
            if (dot1 == null || dot2 == null || dot3 == null) return;

            StopWikiFetchingAnimation();
            _wikiFetchDotsPhase = 0;
            _wikiFetchDotsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            _wikiFetchDotsTimer.Tick += (s, e) =>
            {
                _wikiFetchDotsPhase += 0.25;
                const double amplitude = 5;
                const double phaseOffset = Math.PI * 2 / 3;
                dot1.Y = -amplitude * Math.Max(0, Math.Sin(_wikiFetchDotsPhase));
                dot2.Y = -amplitude * Math.Max(0, Math.Sin(_wikiFetchDotsPhase + phaseOffset));
                dot3.Y = -amplitude * Math.Max(0, Math.Sin(_wikiFetchDotsPhase + phaseOffset * 2));
            };
            _wikiFetchDotsTimer.Start();
        }

        private void StopWikiFetchingAnimation()
        {
            if (_wikiFetchDotsTimer == null) return;
            _wikiFetchDotsTimer.Stop();
            _wikiFetchDotsTimer = null;
        }

        private void SetWikiBadgeRow(string rowName, string badgesPanelName, string commaSeparatedValues)
        {
            var row = this.FindControl<StackPanel>(rowName);
            var badgesPanel = this.FindControl<WrapPanel>(badgesPanelName);
            if (row == null || badgesPanel == null) return;

            badgesPanel.Children.Clear();
            var values = commaSeparatedValues
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(s => s.Length > 0)
                .ToList();

            row.IsVisible = values.Count > 0;
            foreach (var value in values)
                badgesPanel.Children.Add(BuildUpscalerInputBadge(value));
        }

        private void BtnGameWikiLink_Click(object sender, RoutedEventArgs e)
        {
            if (_wikiPageUrl == null) return;
            try
            {
                Process.Start(new ProcessStartInfo { FileName = _wikiPageUrl, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[ManageGameWindow] Could not open game wiki page: {ex.Message}");
            }
        }

        private Border BuildUpscalerInputBadge(string text)
        {
            return new Border
            {
                Background = this.FindResource("BrBgSurface") as IBrush,
                BorderBrush = this.FindResource("BrBorderSubtle") as IBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = (CornerRadius)(this.FindResource("RadiusSmall") ?? new CornerRadius(4)),
                Padding = new Thickness(8, 3),
                Margin = new Thickness(0, 0, 6, 6),
                // MaxWidth + wrapping matters for the wiki-sourced badges (FG Inputs especially -
                // e.g. "DLSSG via Streamline (Use OptiPatcher to unlock DLSS and DLSS-FG inputs
                // without spoofing.)") which can be much longer free text than the main
                // Compatibility List's short tags ("DLSS", "FSR3.1") this was originally built for.
                // Without it, a long value just stretches the badge past the sidebar's edge.
                MaxWidth = 240,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = (double)(this.FindResource("FontSizeCaption") ?? 11.0),
                    FontWeight = FontWeight.SemiBold,
                    Foreground = this.FindResource("BrTextPrimary") as IBrush,
                    TextWrapping = TextWrapping.Wrap
                }
            };
        }

        private void BtnCompatSidebarLink_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    // Prefer this game's own wiki page (set once PopulateWikiDetailsAsync
                    // resolves one) over the generic Compatibility List page.
                    FileName = _wikiPageUrl ?? CompatibilityListService.WikiUrl,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[ManageGameWindow] Could not open Compatibility List link: {ex.Message}");
            }
        }

        private void HandleCompatSidebarRightStickInput(GamepadEventArgs e)
        {
            if (e.Button == GamepadButton.ThumbRightUp)
                _isRightStickUpHeld = e.IsPressed;
            else
                _isRightStickDownHeld = e.IsPressed;

            if (e.IsPressed)
                SetControllerModeActive(true);

            UpdateCompatSidebarScrollTimerState();
        }

        private void UpdateCompatSidebarScrollTimerState()
        {
            var scrollViewer = this.FindControl<ScrollViewer>("ScrollCompatSidebar");
            bool hasDirection = _isRightStickUpHeld ^ _isRightStickDownHeld;
            bool shouldScroll = hasDirection && scrollViewer != null && this.IsVisible;

            if (shouldScroll)
            {
                if (!_compatSidebarScrollTimer.IsEnabled)
                {
                    _compatSidebarScrollVelocity = 0;
                    _compatSidebarScrollTimer.Start();
                    ScrollCompatSidebarViewport(_isRightStickUpHeld ? -10.0 : 10.0);
                }
                return;
            }

            if (_compatSidebarScrollTimer.IsEnabled)
                _compatSidebarScrollTimer.Stop();

            _compatSidebarScrollVelocity = 0;
        }

        private void CompatSidebarScrollTimer_Tick(object? sender, EventArgs e)
        {
            if (_isRightStickUpHeld == _isRightStickDownHeld || !this.IsVisible)
            {
                UpdateCompatSidebarScrollTimerState();
                return;
            }

            _compatSidebarScrollVelocity = Math.Min(28.0, _compatSidebarScrollVelocity + 1.5);
            double delta = 6.0 + _compatSidebarScrollVelocity;

            if (_isRightStickUpHeld)
                delta = -delta;

            ScrollCompatSidebarViewport(delta);
        }

        private void ScrollCompatSidebarViewport(double deltaY)
        {
            var scrollViewer = this.FindControl<ScrollViewer>("ScrollCompatSidebar");
            if (scrollViewer == null || !scrollViewer.IsVisible) return;

            double currentY = scrollViewer.Offset.Y;
            double maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
            double targetY = Math.Clamp(currentY + deltaY, 0, maxY);

            scrollViewer.Offset = new Vector(scrollViewer.Offset.X, targetY);
        }
    }
}
