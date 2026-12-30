// Phase 3 presentation split: MainWindow shell member group.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using OptiscalerClient.Models;
using Avalonia.Input;
using Avalonia.VisualTree;
using OptiscalerClient.Helpers;
using OptiscalerClient.Services;
using OptiscalerClient.Views.Controls;
using Avalonia.Styling;


namespace OptiscalerClient.Views
{
    public partial class MainWindow
    {
        private void MainWindow_SizeChanged(object? sender, SizeChangedEventArgs e)
        {
            UpdateSettingsLayout();
            UpdateEditorWrapLayout();
            UpdateGamesHeaderLayout();
        }

        /// <summary>
        /// Keeps the Games header from overflowing/overlapping as the window shrinks, by moving
        /// between three explicit layout tiers instead of relying on Grid's Auto columns (which
        /// Avalonia measures against effectively unbounded width, so they never shrink on their
        /// own and just spill past the window edge once combined natural width exceeds it):
        ///   Wide:   one row — actions | search | badges, side by side (today's desktop layout).
        ///   Medium: two rows — row 0 splits actions (left) and badges (right); row 1 is the search bar.
        ///   Narrow: three rows — actions, then badges, then the search bar, each full width.
        /// The thresholds aren't fixed pixel values: they're derived from the actions/badges groups'
        /// own measured natural (unwrapped) widths, so the breakpoints automatically track content
        /// changes (localized button text, added/removed buttons) instead of being hand-tuned for
        /// one specific window size.
        /// </summary>
        private void UpdateGamesHeaderLayout()
        {
            if (_gamesHeaderGrid == null || _pnlHeaderActions == null || _pnlHeaderBadges == null || _gamesSearchGrid == null)
                return;

            var totalWidth = _gamesHeaderGrid.Bounds.Width;
            if (totalWidth <= 0)
                return;

            // Un-cap before measuring, otherwise a MaxWidth we set on a previous pass would clamp
            // DesiredSize and we'd be measuring our own prior output instead of the natural size.
            _pnlHeaderActions.MaxWidth = double.PositiveInfinity;
            _pnlHeaderBadges.MaxWidth = double.PositiveInfinity;
            _pnlHeaderActions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _pnlHeaderBadges.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var naturalActionsWidth = _pnlHeaderActions.DesiredSize.Width;
            var naturalBadgesWidth = _pnlHeaderBadges.DesiredSize.Width;

            const double comfortableSearchWidth = 260;
            const double searchMinWidth = 140;
            const double interGroupGap = 32;

            var wideNeeded = naturalActionsWidth + naturalBadgesWidth + comfortableSearchWidth + interGroupGap * 2;
            var mediumNeeded = naturalActionsWidth + naturalBadgesWidth + interGroupGap;

            var tier = totalWidth >= wideNeeded ? 0
                     : totalWidth >= mediumNeeded ? 1
                     : 2;

            if (tier != _gamesHeaderTier)
            {
                _gamesHeaderTier = tier;
                switch (tier)
                {
                    case 0: // Wide: one row, side by side
                        Grid.SetRow(_pnlHeaderActions, 0); Grid.SetColumn(_pnlHeaderActions, 0); Grid.SetColumnSpan(_pnlHeaderActions, 1);
                        Grid.SetRow(_gamesSearchGrid, 0); Grid.SetColumn(_gamesSearchGrid, 1); Grid.SetColumnSpan(_gamesSearchGrid, 1);
                        Grid.SetRow(_pnlHeaderBadges, 0); Grid.SetColumn(_pnlHeaderBadges, 2); Grid.SetColumnSpan(_pnlHeaderBadges, 1);
                        _pnlHeaderActions.Margin = new Thickness(0);
                        _pnlHeaderActions.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
                        _pnlHeaderBadges.Margin = new Thickness(0);
                        _pnlHeaderBadges.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
                        _gamesSearchGrid.Margin = new Thickness(32, 0);
                        break;

                    case 1: // Medium: row 0 = actions | badges, row 1 = search
                        Grid.SetRow(_pnlHeaderActions, 0); Grid.SetColumn(_pnlHeaderActions, 0); Grid.SetColumnSpan(_pnlHeaderActions, 1);
                        Grid.SetRow(_pnlHeaderBadges, 0); Grid.SetColumn(_pnlHeaderBadges, 2); Grid.SetColumnSpan(_pnlHeaderBadges, 1);
                        Grid.SetRow(_gamesSearchGrid, 1); Grid.SetColumn(_gamesSearchGrid, 0); Grid.SetColumnSpan(_gamesSearchGrid, 3);
                        _pnlHeaderActions.Margin = new Thickness(0);
                        _pnlHeaderActions.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
                        _pnlHeaderBadges.Margin = new Thickness(0);
                        _pnlHeaderBadges.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
                        _gamesSearchGrid.Margin = new Thickness(0, 12, 0, 0);
                        break;

                    default: // Narrow: actions, badges, search — each their own full-width row, all centered
                        Grid.SetRow(_pnlHeaderActions, 0); Grid.SetColumn(_pnlHeaderActions, 0); Grid.SetColumnSpan(_pnlHeaderActions, 3);
                        Grid.SetRow(_pnlHeaderBadges, 1); Grid.SetColumn(_pnlHeaderBadges, 0); Grid.SetColumnSpan(_pnlHeaderBadges, 3);
                        Grid.SetRow(_gamesSearchGrid, 2); Grid.SetColumn(_gamesSearchGrid, 0); Grid.SetColumnSpan(_gamesSearchGrid, 3);
                        _pnlHeaderActions.Margin = new Thickness(0);
                        _pnlHeaderActions.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
                        _pnlHeaderBadges.Margin = new Thickness(0, 12, 0, 0);
                        _pnlHeaderBadges.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
                        _gamesSearchGrid.Margin = new Thickness(0, 12, 0, 0);
                        break;
                }
            }

            // Safety net within whichever row(s) each group now occupies: cap it to what that row
            // actually has, so if even a full/half row is too tight, the WrapPanel still wraps
            // internally instead of overflowing.
            double maxSide = tier switch
            {
                0 => Math.Max(90, totalWidth - naturalBadgesWidth - searchMinWidth - interGroupGap * 2), // rough, badges get the symmetric equivalent below
                1 => Math.Max(90, (totalWidth - interGroupGap) / 2),
                _ => totalWidth
            };
            _pnlHeaderActions.MaxWidth = maxSide;
            _pnlHeaderBadges.MaxWidth = tier == 0
                ? Math.Max(90, totalWidth - naturalActionsWidth - searchMinWidth - interGroupGap * 2)
                : maxSide;
        }

        private void UpdateSettingsLayout()
        {
            var settingsGrid = this.FindControl<Grid>("SettingsGrid");
            if (settingsGrid == null) return;

            // Determine number of columns based on window width
            int newColumns = this.Width < 1000 ? 1 : 2;

            // Update column definitions if needed
            if (settingsGrid.ColumnDefinitions.Count != newColumns)
            {
                settingsGrid.ColumnDefinitions.Clear();
                for (int i = 0; i < newColumns; i++)
                {
                    settingsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                }

                // Re-arrange existing elements for new layout
                RearrangeSettingsElements(settingsGrid, newColumns);
            }
        }

        private void RearrangeSettingsElements(Grid settingsGrid, int columns)
        {
            var children = settingsGrid.Children.ToArray();
            settingsGrid.Children.Clear();

            // Get elements in their original order (by row, then column)
            var orderedElements = children
                .Where(child => Grid.GetRow(child) > 0) // Skip header
                .OrderBy(child => Grid.GetRow(child))
                .ThenBy(child => Grid.GetColumn(child))
                .ToList();

            // Add header first
            var header = children.FirstOrDefault(child => Grid.GetRow(child) == 0);
            if (header != null)
            {
                Grid.SetColumnSpan(header, columns);
                settingsGrid.Children.Add(header);
            }

            // Reorganize elements for new layout
            for (int i = 0; i < orderedElements.Count; i++)
            {
                var child = orderedElements[i];
                int newRow = (i / columns) + 1; // +1 for header row
                int newCol = i % columns;

                // Update margins based on new layout
                if (child is Border border)
                {
                    if (columns == 1)
                    {
                        // Single column - no horizontal margins
                        border.Margin = new Thickness(0, 0, 0, 16);
                    }
                    else
                    {
                        // Two columns - add horizontal margins
                        if (newCol == 0)
                        {
                            border.Margin = new Thickness(0, 0, 8, 16);
                        }
                        else
                        {
                            border.Margin = new Thickness(8, 0, 0, 16);
                        }
                    }
                }

                Grid.SetRow(child, newRow);
                Grid.SetColumn(child, newCol);
                settingsGrid.Children.Add(child);
            }

            // Update row definitions
            settingsGrid.RowDefinitions.Clear();
            int totalRows = ((orderedElements.Count + columns - 1) / columns) + 1; // +1 for header
            for (int i = 0; i < totalRows; i++)
            {
                settingsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }
        }

        private void UpdateSearchPlaceholderVisibility()
        {
            if (_txtSearchPlaceholder == null || _txtSearch == null) return;

            if (_txtSearch.IsFocused)
            {
                _txtSearchPlaceholder.IsVisible = false;
            }
            else
            {
                _txtSearchPlaceholder.IsVisible = string.IsNullOrEmpty(_txtSearch.Text);
            }
        }

        internal void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateSearchPlaceholderVisibility();
            if (sender is TextBox textBox)
            {
                ApplyFilter(textBox.Text);
            }
        }

        /// <summary>
        /// Shows the "scan your games" empty state while the library has never been populated
        /// (e.g. the initial scan prompt was dismissed). A scan with no results uses PnlNoUpscalersFound instead.
        /// </summary>
        private void UpdateEmptyLibraryState()
        {
            if (_pnlEmptyLibrary != null)
                _pnlEmptyLibrary.IsVisible = !_hasScanned && (_allGames == null || _allGames.Count == 0);
        }

        private void ApplyFilter(string? searchText)
        {
            UpdateEmptyLibraryState();
            if (_allGames == null) return;

            // In edit mode show all games (including hidden) so the user can reveal them.
            // In normal mode exclude hidden games.
            IEnumerable<Game> source = _isEditMode
                ? _allGames
                : _allGames.Where(g => !g.IsHidden);

            if (_componentService.Config.HideGamesWithoutUpscaler)
                source = source.Where(g => g.HasUpscaler);

            if (_componentService.Config.ShowOnlyInstalled)
                source = source.Where(g => g.IsOptiscalerInstalled);

            if (_componentService.Config.ShowOnlyFavorites)
                source = source.Where(g => g.IsFavorite);

            // Organize mode reorders the whole library, so neither the selectors nor the sorting apply there.
            if (!_isEditMode)
            {
                source = GameLibraryFilterService.Apply(source, AdvancedFilters,
                    game => _viewServices.CompatibilityList.TryGetForGame(game.Name, out var entry) ? entry?.Status : null);
                source = GameLibraryFilterService.Sort(source, _componentService.Config.UiState.SortMode);
            }

            var filtered = string.IsNullOrWhiteSpace(searchText)
                ? source.ToList()
                : source.Where(g => g.Name != null && g.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase)).ToList();

            _games.Clear();
            foreach (var game in filtered)
            {
                _games.Add(game);
            }

            if (_pnlNoUpscalersFound != null)
                _pnlNoUpscalersFound.IsVisible = _hasScanned && _games.Count == 0;
        }

        /// <summary>
        /// Extracts (or reuses the cached) exe icon of every game missing one, off the UI thread,
        /// then refreshes the lists once if anything changed. Icons are the list-mode thumbnail.
        /// </summary>
        private async Task ResolveGameIconsAsync(List<Game> games)
        {
            try
            {
                var pending = games.Where(g => string.IsNullOrEmpty(g.IconImagePath) || !File.Exists(g.IconImagePath)).ToList();
                if (pending.Count == 0) return;

                var changed = 0;
                using var semaphore = new SemaphoreSlim(4, 4);
                await Task.WhenAll(pending.Select(async game =>
                {
                    await semaphore.WaitAsync();
                    try
                    {
                        var icon = await _metadataService.GetOrExtractIconAsync(game);
                        if (icon != game.IconImagePath)
                        {
                            game.IconImagePath = icon;
                            Interlocked.Increment(ref changed);
                        }
                    }
                    finally
                    {
                        semaphore.Release();
                    }
                }));

                if (changed == 0) return;
                Dispatcher.UIThread.Post(() =>
                {
                    RefreshGameLists();
                    _persistenceService.SaveGames(_allGames);
                });
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[MainWindow] Icon resolution failed: {ex.Message}");
            }
        }

        private void RefreshGameLists()
        {
            if (_lstGames != null)
            {
                _lstGames.ItemsSource = null;
                _lstGames.ItemsSource = _games;
            }

            if (_lstGamesGrid != null)
            {
                _lstGamesGrid.ItemsSource = null;
                _lstGamesGrid.ItemsSource = _games;
            }
        }

        internal void TxtSearch_GotFocus(object sender, GotFocusEventArgs e)
        {
            UpdateSearchPlaceholderVisibility();
        }

        internal void TxtSearch_LostFocus(object sender, RoutedEventArgs e)
        {
            UpdateSearchPlaceholderVisibility();
        }

        internal void GameListScrollViewer_PointerWheelChanged(object sender, PointerWheelEventArgs e)
        {
            if (sender is ScrollViewer scrollViewer && e.Delta.Y != 0)
            {
                e.Handled = true;
                // Move manually with boost
                var currentOffset = scrollViewer.Offset;
                var newY = currentOffset.Y - (e.Delta.Y * 120); // 120 for fast and fluid
                scrollViewer.Offset = new Vector(currentOffset.X, Math.Max(0, newY));
            }
        }

        // Grid cards reveal Quick Install / Manage on hover. A finger has no hover: a touch press
        // "enters" the card and the release "exits" it again, so the actions would vanish before
        // they could be tapped. Touch ignores enter/exit and toggles the actions on tap instead.
        private Border? _touchOpenGridCard;

        internal void GameGridCard_PointerEntered(object? sender, PointerEventArgs e)
        {
            if (e.Pointer.Type == PointerType.Touch) return;
            if (_isEditMode) return;
            if (_isCursorHiddenByGamepad) return;
            if (sender is Border card)
            {
                ToggleGridCardHover(card, true);
            }
        }

        internal void GameGridCard_PointerExited(object? sender, PointerEventArgs e)
        {
            if (e.Pointer.Type == PointerType.Touch) return;
            if (sender is Border card)
            {
                ToggleGridCardHover(card, false);
            }
        }

        internal void GameGridCard_Tapped(object? sender, TappedEventArgs e)
        {
            if (e.Pointer.Type != PointerType.Touch || _isEditMode || sender is not Border card) return;

            // Taps on the revealed buttons (Manage, Quick Install, favorite…) belong to them.
            if (e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) != null) return;

            var open = _touchOpenGridCard != card;
            ClearGridCardHoverVisuals();
            _touchOpenGridCard = null;
            if (!open) return;

            ToggleGridCardHover(card, true);
            _touchOpenGridCard = card;
        }

        private void MainWindow_TouchTappedOutsideGridCard(object? sender, TappedEventArgs e)
        {
            if (_touchOpenGridCard == null || e.Pointer.Type != PointerType.Touch) return;
            if (e.Source is Visual source && (source == _touchOpenGridCard || _touchOpenGridCard.IsVisualAncestorOf(source))) return;

            ToggleGridCardHover(_touchOpenGridCard, false);
            _touchOpenGridCard = null;
        }

        private void ToggleGridCardHover(Border card, bool isVisible)
        {
            var overlay = card.GetVisualDescendants()
                .OfType<Border>()
                .FirstOrDefault(x => x.Name == "GridCardHoverOverlay");

            var actions = card.GetVisualDescendants()
                .OfType<Panel>()
                .FirstOrDefault(x => x.Name == "GridCardHoverActions");

            var favoriteBtn = card.GetVisualDescendants()
                .OfType<Button>()
                .FirstOrDefault(x => x.Name == "BtnToggleFavoriteGrid");

            var removeBtn = card.GetVisualDescendants()
                .OfType<Button>()
                .FirstOrDefault(x => x.Name == "BtnRemoveGameGrid");

            bool canRemove = isVisible && card.DataContext is Game game && game.IsManual;
            if (removeBtn != null) removeBtn.IsVisible = canRemove || removeBtn.IsVisible;

            if (overlay == null || actions == null) return;

            bool animationsEnabled = _componentService.Config.AnimationsEnabled;

            if (!animationsEnabled)
            {
                overlay.IsVisible = isVisible;
                actions.IsVisible = isVisible;
                overlay.Opacity = isVisible ? 1 : 0;
                actions.Opacity = isVisible ? 1 : 0;
                actions.IsHitTestVisible = isVisible;

                if (favoriteBtn != null)
                {
                    favoriteBtn.IsVisible = isVisible;
                    favoriteBtn.Opacity = isVisible ? 1 : 0;
                    favoriteBtn.IsHitTestVisible = isVisible;
                }

                if (removeBtn != null)
                {
                    removeBtn.IsVisible = canRemove;
                    removeBtn.Opacity = canRemove ? 1 : 0;
                    removeBtn.IsHitTestVisible = canRemove;
                }
                return;
            }

            EnsureHoverOpacityTransition(overlay);
            EnsureHoverOpacityTransition(actions);
            if (favoriteBtn != null) EnsureHoverOpacityTransition(favoriteBtn);
            if (removeBtn != null) EnsureHoverOpacityTransition(removeBtn);

            overlay.IsVisible = true;
            actions.IsVisible = true;
            actions.IsHitTestVisible = isVisible;
            overlay.Opacity = isVisible ? 1 : 0;
            actions.Opacity = isVisible ? 1 : 0;

            if (favoriteBtn != null)
            {
                favoriteBtn.IsVisible = true;
                favoriteBtn.IsHitTestVisible = isVisible;
                favoriteBtn.Opacity = isVisible ? 1 : 0;
            }

            if (removeBtn != null)
            {
                removeBtn.IsHitTestVisible = canRemove;
                removeBtn.Opacity = canRemove ? 1 : 0;
            }

            if (!isVisible)
            {
                SafeFireAndForget.Run(() => HideGridCardHoverAfterFadeAsync(overlay, actions, favoriteBtn, removeBtn), context: nameof(ToggleGridCardHover));
            }
        }

        private static void EnsureHoverOpacityTransition(Visual visual) =>
            EnsureTransition<Avalonia.Animation.DoubleTransition>(visual, t => t.Property == Visual.OpacityProperty,
                () => new Avalonia.Animation.DoubleTransition
                {
                    Property = Visual.OpacityProperty,
                    Duration = TimeSpan.FromMilliseconds(150),
                    Easing = new Avalonia.Animation.Easings.CubicEaseOut()
                });

        private static void EnsureTransition<TTransition>(Visual visual, Func<TTransition, bool> matches, Func<TTransition> create)
            where TTransition : Avalonia.Animation.ITransition
        {
            visual.Transitions ??= new Avalonia.Animation.Transitions();
            if (visual.Transitions.OfType<TTransition>().Any(matches)) return;
            visual.Transitions.Add(create());
        }

        private static async Task HideGridCardHoverAfterFadeAsync(Border overlay, Panel actions, Button? favoriteBtn = null, Button? removeBtn = null)
        {
            await Task.Delay(170);

            if (overlay.Opacity <= 0.01)
            {
                overlay.IsVisible = false;
            }

            if (actions.Opacity <= 0.01)
            {
                actions.IsVisible = false;
                actions.IsHitTestVisible = false;
            }

            if (favoriteBtn != null && favoriteBtn.Opacity <= 0.01)
            {
                favoriteBtn.IsVisible = false;
                favoriteBtn.IsHitTestVisible = false;
            }

            if (removeBtn != null && removeBtn.Opacity <= 0.01)
            {
                removeBtn.IsVisible = false;
                removeBtn.IsHitTestVisible = false;
            }
        }

        internal void BtnViewList_Click(object sender, RoutedEventArgs e)
        {
            _isGridView = false;
            _componentService.Config.PreferGridView = false;
            _componentService.SaveConfiguration();
            ApplyGameViewMode();
        }

        internal void BtnViewGrid_Click(object sender, RoutedEventArgs e)
        {
            _isGridView = true;
            _componentService.Config.PreferGridView = true;
            _componentService.SaveConfiguration();
            ApplyGameViewMode();
        }

        private void ApplyGameViewMode()
        {
            if (_gameListScrollViewer != null)
            {
                _gameListScrollViewer.IsVisible = !_isGridView;
                _gameListScrollViewer.IsHitTestVisible = !_isGridView;
            }

            if (_gameGridScrollViewer != null)
            {
                _gameGridScrollViewer.IsVisible = _isGridView;
                _gameGridScrollViewer.IsHitTestVisible = _isGridView;
            }

            var activeBg = this.FindResource("BrBgCard") as IBrush ?? Brushes.DimGray;
            var inactiveBg = Brushes.Transparent;
            var activeFg = this.FindResource("BrTextPrimary") as IBrush ?? Brushes.White;
            var inactiveFg = this.FindResource("BrTextSecondary") as IBrush ?? Brushes.Gray;

            if (_btnViewList != null)
            {
                _btnViewList.Background = _isGridView ? inactiveBg : activeBg;
                _btnViewList.Foreground = _isGridView ? inactiveFg : activeFg;
            }

            if (_btnViewGrid != null)
            {
                _btnViewGrid.Background = _isGridView ? activeBg : inactiveBg;
                _btnViewGrid.Foreground = _isGridView ? activeFg : inactiveFg;
            }
        }

        internal void BtnEditMode_Click(object? sender, RoutedEventArgs e)
        {
            _isEditMode = !_isEditMode;
            UpdateGridPanel();
            if (_editModeBanner != null) _editModeBanner.IsVisible = _isEditMode;

            if (_btnEditMode != null)
            {
                if (_isEditMode) _btnEditMode.Classes.Add("BtnActive");
                else _btnEditMode.Classes.Remove("BtnActive");
            }

            if (_isEditMode) _lstGames?.Classes.Add("EditMode");
            else _lstGames?.Classes.Remove("EditMode");

            if (_isEditMode) _lstGamesGrid?.Classes.Add("EditMode");
            else _lstGamesGrid?.Classes.Remove("EditMode");

            ApplyFilter(_txtSearch?.Text);
            Dispatcher.UIThread.Post(() => ApplyEditModeToCards(_isEditMode), DispatcherPriority.Loaded);
        }

        internal void BtnEditModeDone_Click(object? sender, RoutedEventArgs e)
        {
            _isEditMode = false;
            UpdateGridPanel();
            if (_editModeBanner != null) _editModeBanner.IsVisible = false;
            if (_btnEditMode != null) _btnEditMode.Classes.Remove("BtnActive");
            _lstGames?.Classes.Remove("EditMode");
            _lstGamesGrid?.Classes.Remove("EditMode");

            UpdateDisplayOrder();
            _persistenceService.SaveGames(_allGames);

            ApplyFilter(_txtSearch?.Text);
            Dispatcher.UIThread.Post(() => ApplyEditModeToCards(false), DispatcherPriority.Loaded);
        }

        private void UpdateDisplayOrder()
        {
            for (int i = 0; i < _allGames.Count; i++) _allGames[i].DisplayOrder = i;
        }

        private ITemplate<Panel?>? _virtualizedGridPanel;

        /// <summary>
        /// Drag and drop measures every card, so organize mode needs all of them to exist. The normal
        /// view only creates the visible ones.
        /// </summary>
        private void UpdateGridPanel()
        {
            if (_lstGamesGrid == null) return;
            _virtualizedGridPanel ??= _lstGamesGrid.ItemsPanel;
            _lstGamesGrid.ItemsPanel = _isEditMode
                ? new FuncTemplate<Panel?>(() => new WrapPanel
                {
                    ItemWidth = VirtualizingGameGrid.CardWidth,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center
                })
                : _virtualizedGridPanel;
        }

        private void ApplyEditModeToCards(bool editMode)
        {
            var warmBrush = this.FindResource("BrAccentWarm") as IBrush ?? Brushes.Orange;
            var secondaryBrush = this.FindResource("BrTextSecondary") as IBrush ?? Brushes.Gray;

            // List view
            if (_lstGames != null)
            {
                for (int i = 0; i < _games.Count; i++)
                {
                    var container = _lstGames.ContainerFromIndex(i) as ListBoxItem;
                    if (container == null) continue;
                    var game = _games[i];

                    var hideIcon = container.GetVisualDescendants()
                        .OfType<TextBlock>().FirstOrDefault(x => x.Name == "TxtHideIcon");
                    if (hideIcon != null)
                    {
                        hideIcon.Text = game.IsHidden ? "\uE5F5" : "\uE5F2";
                        hideIcon.Foreground = game.IsHidden ? new SolidColorBrush(Color.Parse("#E05252")) : secondaryBrush;
                    }

                    container.Opacity = editMode && game.IsHidden ? 0.4 : 1.0;
                }
            }

            // Grid view
            if (_lstGamesGrid != null)
            {
                for (int i = 0; i < _games.Count; i++)
                {
                    var container = _lstGamesGrid.ContainerFromIndex(i) as ListBoxItem;
                    if (container == null) continue;
                    var game = _games[i];

                    var hideIcon = container.GetVisualDescendants()
                        .OfType<TextBlock>().FirstOrDefault(x => x.Name == "TxtHideIconGrid");
                    if (hideIcon != null)
                    {
                        hideIcon.Text = game.IsHidden ? "\uE5F5" : "\uE5F2";
                        hideIcon.Foreground = game.IsHidden ? new SolidColorBrush(Color.Parse("#E05252")) : secondaryBrush;
                    }

                    var hideLabel = container.GetVisualDescendants()
                        .OfType<TextBlock>().FirstOrDefault(x => x.Name == "TxtHideLabel");
                    if (hideLabel != null)
                    {
                        hideLabel.Text = game.IsHidden ? GetResourceString("TxtShowGame", "Show") : GetResourceString("TxtHideGame", "Hide");
                        hideLabel.Foreground = game.IsHidden ? warmBrush : secondaryBrush;
                    }

                    var overlayBorder = container.GetVisualDescendants()
                        .OfType<Border>().FirstOrDefault(x => x.Name == "GridEditOverlayBorder");
                    if (overlayBorder != null)
                        overlayBorder.Background = game.IsHidden
                            ? new SolidColorBrush(Color.Parse("#CC0B0E16"))
                            : new SolidColorBrush(Color.Parse("#660B0E16"));
                }
            }
        }

        internal void BtnMoveUp_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is Game game)
            {
                int idx = _allGames.IndexOf(game);
                if (idx <= 0) return;
                _allGames.RemoveAt(idx);
                _allGames.Insert(idx - 1, game);
                ApplyFilter(_txtSearch?.Text);
                Dispatcher.UIThread.Post(() => ApplyEditModeToCards(true), DispatcherPriority.Loaded);
            }
        }

        internal void BtnMoveDown_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is Game game)
            {
                int idx = _allGames.IndexOf(game);
                if (idx < 0 || idx >= _allGames.Count - 1) return;
                _allGames.RemoveAt(idx);
                _allGames.Insert(idx + 1, game);
                ApplyFilter(_txtSearch?.Text);
                Dispatcher.UIThread.Post(() => ApplyEditModeToCards(true), DispatcherPriority.Loaded);
            }
        }

        internal void BtnToggleHide_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is Game game)
            {
                game.IsHidden = !game.IsHidden;
                game.HiddenByScan = false;
                Dispatcher.UIThread.Post(() => ApplyEditModeToCards(true), DispatcherPriority.Loaded);
            }
        }

        internal void BtnToggleFavorite_Loaded(object? sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is Game game)
                UpdateFavoriteButton(button, game);
        }

        internal void BtnToggleFavorite_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.DataContext is not Game game) return;

            game.IsFavorite = !game.IsFavorite;
            UpdateFavoriteButton(button, game);
            _persistenceService.SaveGames(_allGames);

            // If the "favorites only" filter is active, toggling a game off must remove it
            // from the currently displayed list right away.
            if (_componentService.Config.ShowOnlyFavorites)
                ApplyFilter(_txtSearch?.Text);
        }

        private void UpdateFavoriteButton(Button button, Game game)
        {
            // Content is a logical-tree value available immediately; GetVisualDescendants()
            // requires the ContentPresenter to have materialized the child into the visual
            // tree first, which hasn't happened yet at Loaded time - that's why the star
            // never painted on startup.
            if (button.Content is not TextBlock icon) return;

            var favoriteBrush = this.FindResource("BrAccentWarm") as IBrush ?? Brushes.Orange;
            var secondaryBrush = this.FindResource("BrTextSecondary") as IBrush ?? Brushes.Gray;

            icon.Text = game.IsFavorite ? "★" : "☆";
            icon.Foreground = game.IsFavorite ? favoriteBrush : secondaryBrush;
        }

        // ItemsControl.ContainerPrepared fires every time a container is handed an item -
        // both on first realization AND when a virtualizing ListBox recycles an existing
        // container for a different item (unlike Loaded, which only fires once). Kept as a
        // safety net for scroll-driven recycling on top of the Loaded-based paint.
        private void GameContainer_FavoriteIconPrepared(object? sender, ContainerPreparedEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _games.Count) return;
            if (e.Container is not Control container) return;

            var button = container.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(x => x.Name == "BtnToggleFavorite" || x.Name == "BtnToggleFavoriteGrid");
            if (button == null) return;

            UpdateFavoriteButton(button, _games[e.Index]);
        }

        private bool _refreshingFilters;

        private LibraryFilters AdvancedFilters => _componentService.Config.UiState.AdvancedFilters ??= new();

        /// <summary>Fills the filter selectors; done every time the flyout opens so the installed versions are current.</summary>
        internal void RefreshAdvancedFilters()
        {
            _refreshingFilters = true;
            try
            {
                var filters = AdvancedFilters;
                var versions = _allGames.Select(game => game.OptiscalerVersion)
                    .Append(filters.InstalledVersion)
                    .OfType<string>()
                    .Where(version => version.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(version => version, VersionComparer.Instance);

                PopulateFilter("CmbSort", _componentService.Config.UiState.SortMode.ToString(),
                [
                    (nameof(LibrarySortMode.NameAscending), GetResourceString("TxtSortNameAscending", "Name (A-Z)")),
                    (nameof(LibrarySortMode.NameDescending), GetResourceString("TxtSortNameDescending", "Name (Z-A)")),
                    (nameof(LibrarySortMode.Platform), GetResourceString("TxtFilterPlatform", "Platform"))
                ], GetResourceString("TxtSortManual", "Manual order"));
                PopulateFilter("CmbFilterPlatform", filters.Platform?.ToString(),
                    Enum.GetNames<GamePlatform>().Select(name => (name, name)));
                PopulateFilter("CmbFilterTechnology", filters.Technology?.ToString(),
                [
                    (nameof(LibraryTechnology.Dlss), "DLSS"),
                    (nameof(LibraryTechnology.Fsr), "FSR"),
                    (nameof(LibraryTechnology.Xess), "XeSS"),
                    (nameof(LibraryTechnology.FrameGeneration), GetResourceString("TxtFrameGeneration", "Frame Generation"))
                ]);
                PopulateFilter("CmbFilterVersion", filters.InstalledVersion, versions.Select(version => (version, version)));
                PopulateFilter("CmbFilterCompatibility", filters.Compatibility?.ToString(),
                [
                    (nameof(CompatibilityStatus.Compatible), GetResourceString("TxtCompatSidebarStatusCompatible", "Compatible with OptiScaler")),
                    (nameof(CompatibilityStatus.NotCompatible), GetResourceString("TxtCompatSidebarStatusNotCompatible", "Not compatible")),
                    (nameof(CompatibilityStatus.SingleOsOnly), GetResourceString("TxtCompatSidebarStatusSingleOs", "Compatible (single OS only)")),
                    (nameof(CompatibilityStatus.Unconfirmed), GetResourceString("TxtCompatSidebarStatusUnconfirmed", "Unconfirmed"))
                ]);
            }
            finally { _refreshingFilters = false; }
        }

        private void PopulateFilter(string comboName, string? selected, IEnumerable<(string Value, string Label)> entries,
            string? defaultLabel = null)
        {
            if (this.FindControl<ComboBox>(comboName) is not { } combo) return;

            combo.Items.Clear();
            combo.Items.Add(new ComboBoxItem { Content = defaultLabel ?? GetResourceString("TxtComponentsShowAll", "Show all") });
            foreach (var (value, label) in entries)
                combo.Items.Add(new ComboBoxItem { Content = label, Tag = value });

            combo.SelectedItem = combo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => item.Tag is string value && value == selected) ?? combo.Items[0];
        }

        internal void AdvancedFilter_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_refreshingFilters || sender is not ComboBox combo) return;

            var value = (combo.SelectedItem as ComboBoxItem)?.Tag as string;
            switch (combo.Name)
            {
                case "CmbSort": _componentService.Config.UiState.SortMode = Enum.TryParse<LibrarySortMode>(value, out var sort) ? sort : LibrarySortMode.Custom; break;
                case "CmbFilterPlatform": AdvancedFilters.Platform = Enum.TryParse<GamePlatform>(value, out var platform) ? platform : null; break;
                case "CmbFilterTechnology": AdvancedFilters.Technology = Enum.TryParse<LibraryTechnology>(value, out var technology) ? technology : null; break;
                case "CmbFilterVersion": AdvancedFilters.InstalledVersion = value; break;
                case "CmbFilterCompatibility": AdvancedFilters.Compatibility = Enum.TryParse<CompatibilityStatus>(value, out var status) ? status : null; break;
            }
            _componentService.SaveConfiguration();
            ApplyFilter(_txtSearch?.Text);
        }

        internal void BtnResetFilters_Click(object? sender, RoutedEventArgs e)
        {
            _componentService.Config.UiState.AdvancedFilters = new();
            RefreshAdvancedFilters();

            _refreshingFilters = true;
            if (_chkHideNoUpscaler != null) _chkHideNoUpscaler.IsChecked = false;
            if (_chkOnlyInstalled != null) _chkOnlyInstalled.IsChecked = false;
            if (_chkOnlyFavorites != null) _chkOnlyFavorites.IsChecked = false;
            _refreshingFilters = false;

            ChkFilters_IsCheckedChanged(sender, e); // Saves and applies everything once.
        }

        internal void ChkFilters_IsCheckedChanged(object? sender, RoutedEventArgs e)
        {
            if (_refreshingFilters) return;
            _componentService.Config.HideGamesWithoutUpscaler = _chkHideNoUpscaler?.IsChecked == true;
            _componentService.Config.ShowOnlyInstalled = _chkOnlyInstalled?.IsChecked == true;
            _componentService.Config.ShowOnlyFavorites = _chkOnlyFavorites?.IsChecked == true;
            _componentService.SaveConfiguration();
            ApplyFilter(_txtSearch?.Text);
        }

        internal void DragHandle_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (!_isEditMode) return;
            if (sender is not Control handle || handle.DataContext is not Game game) return;
            if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) return;

            _draggedGame = game;
            _isDragging = false;
            _currentDropIndex = -1;
            _dragCaptureControl = handle;

            _dragStartPos = e.GetPosition(_dragGhostCanvas);

            // Find the ListBoxItem container so we can read its bounds and compute offset
            _dragSourceContainer = handle.GetVisualAncestors().OfType<ListBoxItem>().FirstOrDefault();
            if (_dragSourceContainer != null && _dragGhostCanvas != null)
            {
                var srcOrigin = _dragSourceContainer.TranslatePoint(new Point(0, 0), _dragGhostCanvas);
                if (srcOrigin.HasValue)
                    _ghostOffset = new Point(_dragStartPos.X - srcOrigin.Value.X,
                                             _dragStartPos.Y - srcOrigin.Value.Y);
            }

            e.Pointer.Capture(handle);
            handle.AddHandler(InputElement.PointerMovedEvent, OnDragPointerMoved, handledEventsToo: true);
            handle.AddHandler(InputElement.PointerReleasedEvent, OnDragPointerReleased, handledEventsToo: true);
            e.Handled = true;
        }

        private void OnDragPointerMoved(object? sender, PointerEventArgs e)
        {
            if (!_isEditMode || _draggedGame == null || _dragGhostCanvas == null) return;

            var pos = e.GetPosition(_dragGhostCanvas);

            if (!_isDragging)
            {
                var d = pos - _dragStartPos;
                if (Math.Abs(d.X) < 6 && Math.Abs(d.Y) < 6) return;
                _isDragging = true;
                StartDragVisuals();
            }

            // Move ghost to follow the pointer (offset preserves grab point)
            if (_dragGhost != null)
            {
                Canvas.SetLeft(_dragGhost, pos.X - _ghostOffset.X);
                Canvas.SetTop(_dragGhost, pos.Y - _ghostOffset.Y);
            }

            UpdateDropIndicator(pos);
            e.Handled = true;
        }

        private async void OnDragPointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            try
            {
                try
                {
                    // Unsubscribe and release capture
                    if (_dragCaptureControl != null)
                    {
                        _dragCaptureControl.RemoveHandler(InputElement.PointerMovedEvent, OnDragPointerMoved);
                        _dragCaptureControl.RemoveHandler(InputElement.PointerReleasedEvent, OnDragPointerReleased);
                        e.Pointer.Capture(null);
                    }

                    if (!_isDragging || _draggedGame == null)
                    {
                        CleanupDragState();
                        return;
                    }

                    int srcDisplayIndex = _games.IndexOf(_draggedGame);
                    int targetIndex = _currentDropIndex;
                    var dragged = _draggedGame;

                    // Fade out ghost
                    if (_dragGhost != null)
                    {
                        _dragGhost.Transitions = new Avalonia.Animation.Transitions
                        {
                            new Avalonia.Animation.DoubleTransition
                            {
                                Property = Visual.OpacityProperty,
                                Duration = TimeSpan.FromMilliseconds(140),
                                Easing   = new Avalonia.Animation.Easings.CubicEaseIn()
                            }
                        };
                        _dragGhost.Opacity = 0;
                        await Task.Delay(140);
                    }

                    CleanupDragState();

                    // Execute reorder (translate the display insertion slot into the backing list)
                    bool noOp = targetIndex < 0 || srcDisplayIndex < 0
                                || targetIndex == srcDisplayIndex || targetIndex == srcDisplayIndex + 1;
                    if (!noOp)
                    {
                        int destDisplayIndex = targetIndex > srcDisplayIndex ? targetIndex - 1 : targetIndex;
                        MoveGameToDisplayIndex(dragged, destDisplayIndex);
                    }

                    ApplyFilter(_txtSearch?.Text);
                    Dispatcher.UIThread.Post(() => ApplyEditModeToCards(true), DispatcherPriority.Loaded);
                }
                catch (Exception ex)
                {
                    CleanupDragState();
                    DebugWindow.Log($"[MainWindow] Drag/drop failed: {ex.Message}");
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(OnDragPointerReleased));
            }
        }

        public bool IsEditMode => _isEditMode;

        public bool IsGamepadDragging => _isDragging && _draggedGame != null;

        private ListBox? ActiveGameList => _isGridView ? _lstGamesGrid : _lstGames;

        public void GamepadBeginDrag(int itemIndex)
        {
            if (!_isEditMode || itemIndex < 0 || itemIndex >= _games.Count) return;

            var list = ActiveGameList;
            if (list == null) return;

            var container = list.ContainerFromIndex(itemIndex) as ListBoxItem;
            if (container == null) return;

            if (_isGridView) MeasureGridLayout();
            else _itemLayoutHeight = container.Bounds.Height;

            _draggedGame = _games[itemIndex];
            _isDragging = true;
            _currentDropIndex = itemIndex;
            _originalGamepadDragIndex = itemIndex;
            _dragSourceContainer = container;

            container.Opacity = 0.4;
            container.ZIndex = 100;
        }

        public void GamepadMoveDrag(int deltaRow, int deltaCol)
        {
            if (!_isDragging || _draggedGame == null) return;

            int newIndex = _currentDropIndex;
            if (_isGridView)
            {
                int cols = _gridColCount > 0 ? _gridColCount : 1;
                int r = _currentDropIndex / cols;
                int c = _currentDropIndex % cols;

                c = Math.Clamp(c + deltaCol, 0, cols - 1);
                r += deltaRow;

                newIndex = Math.Clamp(r * cols + c, 0, _games.Count - 1);
            }
            else
            {
                newIndex = Math.Clamp(_currentDropIndex + deltaRow, 0, _games.Count - 1);
            }

            if (newIndex != _currentDropIndex)
            {
                _currentDropIndex = newIndex;

                var list = ActiveGameList;
                if (list != null)
                {
                    AnimateGap(_originalGamepadDragIndex, _currentDropIndex, animateSource: true);
                    list.ScrollIntoView(_currentDropIndex);
                }
            }
        }

        public void GamepadEndDrag(bool commit)
        {
            if (!_isDragging || _draggedGame == null) return;

            var gameToSave = _draggedGame;
            int finalIndex = _currentDropIndex;
            int originalIndex = _originalGamepadDragIndex;

            CleanupDragState();
            _originalGamepadDragIndex = -1;

            _gamepadHelper?.SuppressVisibilityJump(800);

            if (commit && originalIndex >= 0 && finalIndex != originalIndex)
            {
                MoveGameToDisplayIndex(gameToSave, finalIndex);
                ApplyFilter(_txtSearch?.Text);
                var newDisplayIndex = _games.IndexOf(gameToSave);
                if (newDisplayIndex < 0) newDisplayIndex = finalIndex;

                var list = ActiveGameList;
                if (list != null)
                {
                    list.SelectedIndex = newDisplayIndex;
                    list.ScrollIntoView(newDisplayIndex);

                    Dispatcher.UIThread.Post(() =>
                    {
                        var newContainer = list.ContainerFromIndex(newDisplayIndex) as ListBoxItem;
                        newContainer?.Focus();
                    }, DispatcherPriority.Loaded);
                }
                Dispatcher.UIThread.Post(() => ApplyEditModeToCards(true), DispatcherPriority.Loaded);
            }
            else
            {
                var list = ActiveGameList;
                if (list != null && originalIndex >= 0)
                {
                    list.ScrollIntoView(originalIndex);
                    Dispatcher.UIThread.Post(() =>
                    {
                        var originalContainer = list.ContainerFromIndex(originalIndex) as ListBoxItem;
                        originalContainer?.Focus();
                    }, DispatcherPriority.Loaded);
                }
                if (commit)
                {
                    ApplyFilter(_txtSearch?.Text);
                    Dispatcher.UIThread.Post(() => ApplyEditModeToCards(true), DispatcherPriority.Loaded);
                }
            }
        }

        /// <summary>
        /// Moves <paramref name="game"/> to <paramref name="destDisplayIndex"/> in the visible
        /// <see cref="_games"/> list, translating that position into the backing
        /// <see cref="_allGames"/> order so hidden/filtered games keep their relative order.
        /// </summary>
        private void MoveGameToDisplayIndex(Game game, int destDisplayIndex)
        {
            int srcIdx = _allGames.IndexOf(game);
            if (srcIdx < 0) return;

            var others = _games.Where(g => !ReferenceEquals(g, game)).ToList();
            int insertAt;
            if (others.Count == 0)
                insertAt = _allGames.Count;
            else if (destDisplayIndex <= 0)
                insertAt = _allGames.IndexOf(others[0]);
            else if (destDisplayIndex >= others.Count)
                insertAt = _allGames.IndexOf(others[^1]) + 1;
            else
                insertAt = _allGames.IndexOf(others[destDisplayIndex]);

            if (insertAt < 0) insertAt = _allGames.Count;
            _allGames.RemoveAt(srcIdx);
            if (insertAt > srcIdx) insertAt--;
            insertAt = Math.Clamp(insertAt, 0, _allGames.Count);
            _allGames.Insert(insertAt, game);
        }

        public void GamepadToggleHide(int itemIndex)
        {
            if (!_isEditMode || _isDragging || itemIndex < 0 || itemIndex >= _games.Count) return;
            var game = _games[itemIndex];
            game.IsHidden = !game.IsHidden;
            game.HiddenByScan = false;
            Dispatcher.UIThread.Post(() => ApplyEditModeToCards(true), DispatcherPriority.Loaded);
        }

        private void StartDragVisuals()
        {
            if (_dragGhostCanvas == null || _dragSourceContainer == null || _draggedGame == null) return;

            // Dim source item in place (keeps layout gap)
            _dragSourceContainer.Opacity = 0.12;

            // Create floating ghost
            _dragGhost = CreateDragGhost(_draggedGame, _dragSourceContainer);
            var srcOrigin = _dragSourceContainer.TranslatePoint(new Point(0, 0), _dragGhostCanvas);
            if (srcOrigin.HasValue)
            {
                Canvas.SetLeft(_dragGhost, srcOrigin.Value.X);
                Canvas.SetTop(_dragGhost, srcOrigin.Value.Y);
            }
            _dragGhost.ZIndex = 20;
            _dragGhostCanvas.Children.Add(_dragGhost);

            // Insert line for list view only
            if (!_isGridView && _lstGames != null)
            {
                var accentBrush = this.FindResource("BrAccent") as IBrush ?? Brushes.MediumPurple;
                _dragInsertLine = new Border
                {
                    Height = 3,
                    Width = Math.Max(_lstGames.Bounds.Width - 24, 200),
                    Background = accentBrush,
                    CornerRadius = new CornerRadius(1.5),
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(_dragInsertLine, 12);
                _dragInsertLine.ZIndex = 10;
                _dragGhostCanvas.Children.Add(_dragInsertLine);
            }

            // Snapshot item layout positions BEFORE any transforms are applied
            SnapshotItemPositions();
            if (_isGridView) MeasureGridLayout();
        }

        private Border CreateDragGhost(Game game, ListBoxItem sourceItem)
        {
            var accentBrush = this.FindResource("BrAccent") as IBrush ?? Brushes.MediumPurple;
            var textBrush = this.FindResource("BrTextPrimary") as IBrush ?? Brushes.White;
            var secondaryBrush = this.FindResource("BrTextSecondary") as IBrush ?? Brushes.Gray;

            var ghost = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xEC, 0x16, 0x18, 0x2C)),
                BorderBrush = accentBrush,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(12),
                IsHitTestVisible = false,
                Opacity = 0.96,
                BoxShadow = new BoxShadows(new BoxShadow
                {
                    Blur = 28,
                    Color = Color.FromArgb(120, 0, 0, 0),
                    OffsetY = 10
                }),
                RenderTransform = new ScaleTransform(1.04, 1.04),
                RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                Width = sourceItem.Bounds.Width,
                Height = sourceItem.Bounds.Height,
                Child = new StackPanel
                {
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Spacing = 10,
                    Children =
                    {
                        new TextBlock
                        {
                            Text                = "\uEEB9",  // game controller icon (FluentSystemIcons-Regular)
                            FontFamily          = new FontFamily("avares://OptiscalerClient/assets/FluentSystemIcons-Regular.ttf#FluentSystemIcons-Regular"),
                            FontSize            = 28,
                            Foreground          = accentBrush,
                            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center
                        },
                        new TextBlock
                        {
                            Text                = game.Name,
                            Foreground          = textBrush,
                            FontWeight          = FontWeight.SemiBold,
                            FontSize            = 15,
                            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                            TextWrapping        = TextWrapping.Wrap,
                            MaxWidth            = Math.Max(sourceItem.Bounds.Width - 40, 80),
                            TextAlignment       = TextAlignment.Center
                        },
                        new TextBlock
                        {
                            Text                = game.Platform.ToString(),
                            Foreground          = secondaryBrush,
                            FontSize            = 11,
                            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center
                        }
                    }
                }
            };
            return ghost;
        }

        private void UpdateDropIndicator(Point posInCanvas)
        {
            if (_dragGhostCanvas == null) return;

            int newDrop;
            bool isGridDrop = _isGridView && _lstGamesGrid != null;
            if (isGridDrop)
            {
                var origin = _lstGamesGrid!.TranslatePoint(new Point(0, 0), _dragGhostCanvas);
                if (!origin.HasValue) return;
                var posInGrid = new Point(posInCanvas.X - origin.Value.X, posInCanvas.Y - origin.Value.Y);
                newDrop = GetDropIndexFromGridGeometry(posInGrid);
            }
            else if (_lstGames != null && _itemLayoutTops.Count > 0)
            {
                newDrop = GetDropIndexFromListGeometry(posInCanvas.Y);
                isGridDrop = false;
            }
            else
            {
                return;
            }

            _currentDropIndex = newDrop;

            // Only re-animate when the target slot actually changes
            if (_currentDropIndex == _lastAnimatedDropIndex) return;
            _lastAnimatedDropIndex = _currentDropIndex;
            int srcIdx = _games.IndexOf(_draggedGame!);
            AnimateGap(srcIdx, _currentDropIndex);
            if (!isGridDrop) PositionInsertLine(_currentDropIndex);
        }

        // Compute list drop index from SNAPSHOT positions to avoid transform feedback loop.
        private int GetDropIndexFromListGeometry(double yInCanvas)
        {
            for (int i = 0; i < _games.Count; i++)
            {
                if (i >= _itemLayoutTops.Count || double.IsNaN(_itemLayoutTops[i])) continue;
                if (yInCanvas < _itemLayoutTops[i] + _itemLayoutHeight / 2) return i;
            }
            return _games.Count;
        }

        private void PositionInsertLine(int insertIndex)
        {
            if (_dragInsertLine == null || _itemLayoutTops.Count == 0) return;
            int count = _games.Count;
            if (count == 0) return;

            int clamped = Math.Clamp(insertIndex, 0, count);
            double lineY;

            if (clamped == 0 && !double.IsNaN(_itemLayoutTops[0]))
                lineY = _itemLayoutTops[0];
            else if (clamped >= count && !double.IsNaN(_itemLayoutTops[count - 1]))
                lineY = _itemLayoutTops[count - 1] + _itemLayoutHeight;
            else if (clamped > 0 && clamped < count
                     && !double.IsNaN(_itemLayoutTops[clamped - 1])
                     && !double.IsNaN(_itemLayoutTops[clamped]))
                lineY = (_itemLayoutTops[clamped - 1] + _itemLayoutHeight + _itemLayoutTops[clamped]) / 2.0;
            else
                return;

            Canvas.SetTop(_dragInsertLine, lineY - 1.5);
        }

        private void SnapshotItemPositions()
        {
            _itemLayoutTops.Clear();
            _itemLayoutHeight = _dragSourceContainer?.Bounds.Height ?? 160;
            if (_lstGames == null || _dragGhostCanvas == null || _isGridView) return;

            for (int i = 0; i < _games.Count; i++)
            {
                var c = _lstGames.ContainerFromIndex(i) as ListBoxItem;
                var p = c?.TranslatePoint(new Point(0, 0), _dragGhostCanvas);
                _itemLayoutTops.Add(p.HasValue ? p.Value.Y : double.NaN);
            }
        }

        private void MeasureGridLayout()
        {
            _gridColCount = 0;
            _gridHGap = 0;
            _gridVGap = 0;
            if (_lstGamesGrid == null || _games.Count < 1) return;

            var c0 = _lstGamesGrid.ContainerFromIndex(0) as ListBoxItem;
            if (c0 == null) return;

            _gridItemWidth = c0.Bounds.Width;
            _gridItemHeight = c0.Bounds.Height;

            var p0 = c0.TranslatePoint(new Point(0, 0), _lstGamesGrid);
            if (!p0.HasValue) return;
            _gridOriginX = p0.Value.X;
            _gridOriginY = p0.Value.Y;

            // Count items on the first row
            for (int i = 0; i < _games.Count; i++)
            {
                var ci = _lstGamesGrid.ContainerFromIndex(i) as ListBoxItem;
                if (ci == null) continue;
                var pi = ci.TranslatePoint(new Point(0, 0), _lstGamesGrid);
                if (!pi.HasValue) continue;
                if (Math.Abs(pi.Value.Y - p0.Value.Y) > 10) break;
                _gridColCount++;
            }
            if (_gridColCount == 0) _gridColCount = 1;

            // Horizontal gap from item 0 → 1
            if (_gridColCount > 1)
            {
                var c1 = _lstGamesGrid.ContainerFromIndex(1) as ListBoxItem;
                var p1 = c1?.TranslatePoint(new Point(0, 0), _lstGamesGrid);
                if (p1.HasValue)
                    _gridHGap = p1.Value.X - (p0.Value.X + _gridItemWidth);
            }

            // Vertical gap from row 0 → 1
            if (_games.Count > _gridColCount)
            {
                var cNext = _lstGamesGrid.ContainerFromIndex(_gridColCount) as ListBoxItem;
                var pNext = cNext?.TranslatePoint(new Point(0, 0), _lstGamesGrid);
                if (pNext.HasValue)
                    _gridVGap = pNext.Value.Y - (p0.Value.Y + _gridItemHeight);
            }
        }

        private void AnimateGap(int srcIndex, int dropIndex, bool animateSource = false)
        {
            if (_isGridView)
                AnimateGridGap(srcIndex, dropIndex, animateSource);
            else
                AnimateListGap(srcIndex, dropIndex, animateSource);
        }

        private void AnimateGridGap(int srcIndex, int dropIndex, bool animateSource = false)
        {
            if (_lstGamesGrid == null || _gridColCount == 0) return;
            double cellW = _gridItemWidth + _gridHGap;
            double cellH = _gridItemHeight + _gridVGap;
            var ic = System.Globalization.CultureInfo.InvariantCulture;

            ForEachDragContainer(_lstGamesGrid, srcIndex, animateSource, (container, i) =>
            {
                // Virtual index: where this item ends up if src is removed and re-inserted at dropIndex
                int vIdx = GetVirtualIndex(i, srcIndex, dropIndex);

                // Natural grid position (based on original index)
                double natX = (i % _gridColCount) * cellW;
                double natY = (i / _gridColCount) * cellH;

                // Target grid position (based on virtual index)
                double tgtX = (vIdx % _gridColCount) * cellW;
                double tgtY = (vIdx / _gridColCount) * cellH;

                double dx = tgtX - natX;
                double dy = tgtY - natY;

                BeginDragTransform(container, animateSource && i == srcIndex);

                if (Math.Abs(dx) < 0.5 && Math.Abs(dy) < 0.5)
                    container.RenderTransform = TransformOperations.Parse("translateX(0px) translateY(0px)");
                else
                    container.RenderTransform = TransformOperations.Parse(
                        $"translateX({dx.ToString("F1", ic)}px) translateY({dy.ToString("F1", ic)}px)");
            });
        }

        private void AnimateListGap(int srcIndex, int dropIndex, bool animateSource = false)
        {
            if (_lstGames == null) return;
            double gap = _itemLayoutHeight + 8;
            var ic = System.Globalization.CultureInfo.InvariantCulture;

            ForEachDragContainer(_lstGames, srcIndex, animateSource, (container, i) =>
            {
                int vIdx = GetVirtualIndex(i, srcIndex, dropIndex);
                double shift = (vIdx - i) * gap;

                BeginDragTransform(container, animateSource && i == srcIndex);

                if (Math.Abs(shift) < 0.5)
                    container.RenderTransform = TransformOperations.Parse("translateY(0px)");
                else
                    container.RenderTransform = TransformOperations.Parse($"translateY({shift.ToString("F1", ic)}px)");
            });
        }

        // Maps an item's original index to its slot after src is removed and re-inserted at dropIndex.
        private static int GetVirtualIndex(int index, int srcIndex, int dropIndex)
        {
            if (index == srcIndex) return dropIndex;
            if (dropIndex <= srcIndex)
            {
                if (index < dropIndex) return index;    // before gap: stay
                return index < srcIndex ? index + 1 : index; // between drop and src: shift right
            }
            return index > srcIndex && index <= dropIndex ? index - 1 : index; // between src and drop: shift left
        }

        private void ForEachDragContainer(ListBox list, int srcIndex, bool animateSource, Action<ListBoxItem, int> apply)
        {
            for (int i = 0; i < _games.Count; i++)
            {
                var container = list.ContainerFromIndex(i) as ListBoxItem;
                if (container == null) continue;
                if (!animateSource && i == srcIndex) continue;
                apply(container, i);
            }
        }

        private static void BeginDragTransform(Control container, bool isAnimatedSource)
        {
            EnsureTransformTransition(container);
            if (isAnimatedSource) container.ZIndex = 100;
        }

        private static void EnsureTransformTransition(Control ctrl) =>
            EnsureTransition<Avalonia.Animation.TransformOperationsTransition>(ctrl,
                t => Equals(t.Property, Visual.RenderTransformProperty),
                () => new Avalonia.Animation.TransformOperationsTransition
                {
                    Property = Visual.RenderTransformProperty,
                    Duration = TimeSpan.FromMilliseconds(130),
                    Easing = new Avalonia.Animation.Easings.CubicEaseOut()
                });

        private void ResetGridItemTransforms()
        {
            if (_lstGamesGrid == null || _gridColCount == 0) return;
            ResetContainerTransforms(_lstGamesGrid, "translateX(0px) translateY(0px)", ensureTransition: true);
            _gridColCount = 0;
        }

        private void ResetItemTransforms()
        {
            if (_lstGames == null || _itemLayoutTops.Count == 0) return;
            ResetContainerTransforms(_lstGames, "translateY(0px)", ensureTransition: false);
            _lastAnimatedDropIndex = -2;
            _itemLayoutTops.Clear();
        }

        private void ResetContainerTransforms(ListBox list, string zeroTransform, bool ensureTransition)
        {
            for (int i = 0; i < _games.Count; i++)
            {
                var container = list.ContainerFromIndex(i) as ListBoxItem;
                if (container?.RenderTransform == null) continue;
                if (ensureTransition) EnsureTransformTransition(container);
                container.RenderTransform = TransformOperations.Parse(zeroTransform);
                container.ZIndex = 0;
            }
        }

        private void CleanupDragState()
        {
            ResetItemTransforms();
            ResetGridItemTransforms();
            if (_dragGhostCanvas != null)
            {
                if (_dragGhost != null) { _dragGhostCanvas.Children.Remove(_dragGhost); _dragGhost = null; }
                if (_dragInsertLine != null) { _dragGhostCanvas.Children.Remove(_dragInsertLine); _dragInsertLine = null; }
            }
            if (_dragSourceContainer != null) { _dragSourceContainer.Opacity = 1.0; _dragSourceContainer = null; }
            _isDragging = false;
            _draggedGame = null;
            _dragCaptureControl = null;
            _currentDropIndex = -1;
        }

        // Compute drop index from measured grid geometry (immune to RenderTransform feedback loop).
        private int GetDropIndexFromGridGeometry(Point posInGrid)
        {
            if (_gridColCount == 0) return _games.Count;
            double cellW = _gridItemWidth + _gridHGap;
            double cellH = _gridItemHeight + _gridVGap;

            double relX = posInGrid.X - _gridOriginX;
            double relY = posInGrid.Y - _gridOriginY;

            int col = Math.Clamp((int)(relX / cellW), 0, _gridColCount - 1);
            int row = Math.Max(0, (int)(relY / cellH));

            // Within the cell, left or right of the item's horizontal centre?
            double localX = relX - col * cellW;
            bool rightHalf = localX > _gridItemWidth / 2.0;

            int idx = row * _gridColCount + col;
            if (rightHalf) idx++;

            return Math.Clamp(idx, 0, _games.Count);
        }

        private async void BtnGuide_Click2(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var guide = new GuideWindow(this);
                    await guide.ShowDialog(this);
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] Guide dialog failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnGuide_Click2));
            }
        }
    }
}
