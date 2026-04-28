# Theme System — Feature Specification

## Overview
Spark supports switchable color themes. The active theme is persisted in user
settings (`%AppData%/Spark/spark_settings.json`) and applied on startup.

## Architecture

### Palette / Structure Split
Each theme file is a **complete ResourceDictionary** that defines:
1. **Palette brushes** — a fixed set of semantic brush keys (`DeepBg`, `WindowBg`,
   `PanelBg`, `TextFg`, `AccentBrush`, etc.). Every theme must define exactly
   these keys. No control template may reference a color that isn't in this set.
2. **Structural styles** — button templates, combo box templates, tab styles, etc.
   These reference the palette keys via `{StaticResource}` and are **identical
   across all themes** because they only vary by color.

Because the structural styles are shared, adding a new theme only requires
writing a new palette block. The structure is duplicated into each file by
convention (not merged separately) so each `.xaml` is self-contained and can
be loaded as a single dictionary swap.

### Palette Keys (contract)
Every theme must define these brush resources:

| Key | Semantic role |
|-----|--------------|
| `DeepBg` | Deepest inset backgrounds |
| `WindowBg` | Main window background |
| `CenterBg` | Gallery/center area background |
| `PanelBg` | Side panel backgrounds |
| `ControlBg` | Input control backgrounds |
| `ControlHover` | Hover state for controls |
| `StackShadow1` | Card/stack shadow tint |
| `ToolbarBg` | Top toolbar background |
| `TextFg` | Default text |
| `BrightFg` | Emphasized text |
| `DimFg` | De-emphasized / hint text |
| `CodeFg` | Code/monospace text |
| `DisabledFg` | Disabled control text |
| `AccentBrush` | Primary accent (buttons, highlights) |
| `SecondAccent` | Secondary accent |
| `BorderBrush` | Control borders |
| `GoldBrush` | Trigger words, stars |
| `OverlayBg` | Semi-transparent overlays |
| `WarningBg` | Warning highlight |
| `BlueBtnBg` | Panel button background |
| `StopRedBrush` | Stop/cancel accent |

### Theme Files
| File | Description |
|------|-------------|
| `DarkTheme.xaml` | Existing dark theme (default) |
| `LightTheme.xaml` | New light/warm-gray theme |

### Runtime Switching
`ThemeManager` (static helper) owns the swap logic:
1. Removes the current theme dictionary from `Application.Resources.MergedDictionaries`.
2. Loads the new theme dictionary from a pack URI.
3. Adds it to `MergedDictionaries`.

All controls pick up the new brushes because `{StaticResource}` references
resolve from the application-level dictionary.

### Persistence
`AppSettings` — a small JSON file at `%AppData%/Spark/spark_settings.json`:
```json
{
  "theme": "Dark"
}
```
Loaded at startup before the main window is shown. Saved on change.

### UI Surface
The existing ⚙ Options toolbar button opens the project settings editor.
A new **"Theme"** combo box is added to the toolbar (right side, before ⚙ Options)
so theme switching is always one click away without opening a dialog.

## Deliverables
1. `Spark/Services/ThemeManager.cs` — static swap logic + persistence
2. `Spark/LightTheme.xaml` — light palette + shared structure
3. Updated `App.xaml.cs` — apply saved theme on startup
4. Updated `MainWindow.xaml` — theme selector combo in toolbar
5. Updated `MainViewModel.cs` — expose theme list and selected theme
