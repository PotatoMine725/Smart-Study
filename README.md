<div align="center">

<img src="docs/assets/icon-source/png/icon-256.png" alt="Smart Study Planner icon" width="112">

# Smart Study Planner

**A Windows study planner that turns deadlines into a balanced daily schedule.**
Offline, no account, your data stays on your computer.

[![CI](https://github.com/PotatoMine725/Smart-Study/actions/workflows/ci.yml/badge.svg?branch=dev)](https://github.com/PotatoMine725/Smart-Study/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/license-Apache%202.0-blue.svg)](LICENSE)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)

[Features](#features) · [Getting started](#getting-started) · [How it works](#how-it-works) · [Roadmap](#roadmap) · [Contributing](#contributing)

</div>

Smart Study Planner is a desktop app for college students. You enter your subjects, tasks and deadlines. The app ranks the tasks, flags the risky ones and decides what to study on each day.

The interface is in Vietnamese. The code and most of the documentation are in English.

## Features

| Feature | What it does |
|---|---|
| **Today's plan** | The Dashboard shows what to study today, the five most urgent tasks and how the semester is going. |
| **Automatic scheduling** | Spreads work over the coming days within a daily limit of 1 to 8 hours. Long tasks are split into parts. |
| **Priority and risk** | Scores each task by deadline, type, subject credits and difficulty, and rates its risk from Low to Critical. |
| **Quick entry** | Paste a class announcement and the app suggests the type, difficulty and deadline. The pasted text becomes the task name, so you can shorten it before saving. |
| **Focus sessions** | A study timer that records your minutes and keeps the task's notes and links at hand. |
| **Analytics** | Progress per subject, minutes per day, an activity heatmap, study streak and a productivity score. |
| **Notes and links** | Attach notes and web links to any task. |
| **Reminders** | Windows notifications for urgent tasks while the app runs in the system tray. |
| **Light and dark themes** | Switch at any time. |

### On-device machine learning

All models are trained and run on your computer with ML.NET.

| Model | What it does | When it is unsure |
|---|---|---|
| **Study time predictor** | Estimates how many minutes a task needs | Uses a formula when confidence is below 60% |
| **Task type classifier** | Recognises exams, homework, projects and other types from text | Uses keyword rules |

The study time predictor starts from synthetic data. You can retrain it on your own sessions once you have at least 50 recorded results.

The app can also suggest new priority weights from your study history. This part is rule-based, and nothing changes until you accept the suggestion.

## Getting started

You need Windows 10 (build 19041) or later and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). There is no installer yet, so build the app from source:

```powershell
git clone https://github.com/PotatoMine725/Smart-Study.git
cd Smart-Study
dotnet run --project SmartStudyPlanner
```

On first launch:

1. Create a semester with its start and end dates.
2. Add your subjects and their credits.
3. Add tasks with a deadline and difficulty. The Dashboard then shows today's plan.

### Keyboard shortcuts

| Key | Action |
|---|---|
| `/` or `Ctrl+K` | Search tasks |
| `N` or `Ctrl+N` | Add a task |
| `Ctrl+S` | Save |
| `Ctrl+Enter` | Submit the open form |
| `Esc` | Close the open panel |

### Where your data is stored

| Data | Location |
|---|---|
| Semesters, subjects, tasks and study history | `SmartStudyData.db` next to the app's `.exe` |
| Study streak and daily limit | `streak_data.json` and `capacity.txt` next to the `.exe` |
| Trained models | `%AppData%\SmartStudyPlanner\models` |
| Priority weights you accepted | `%LocalAppData%\SmartStudyPlanner\weight_config.json` |

Debug and Release builds run from different folders, so each has its own database. To back up your data, close the app and copy these files.

## How it works

```mermaid
flowchart LR
    A[Parse input] --> B[Prioritize] --> C[Balance workload] --> D[Assess risk] --> E[Adapt]
    C --> F[Daily schedule]
    E --> G[Suggestions]
```

1. **Parse input** cleans up the text you typed.
2. **Prioritize** gives each task a score from four weighted factors and a few urgency rules.
3. **Balance workload** places each task on the earliest day with room, then an optimizer evens out the load without breaking the hard limits.
4. **Assess risk** looks at deadline pressure, missing progress and drops in performance.
5. **Adapt** compares progress with the semester calendar and suggests adjustments.

### Technology

| Area | Technology |
|---|---|
| Language and UI | C# on .NET 10, WPF, CommunityToolkit.Mvvm |
| Storage | SQLite through Entity Framework Core 10 |
| Machine learning | ML.NET 3 (FastTree regression, maximum entropy classification) |
| Notifications | Microsoft.Toolkit.Uwp.Notifications |
| Tests | xUnit, run on Windows by GitHub Actions |

### Project structure

```text
SmartStudyPlanner/         WPF app: views, view models, themes, ML.NET models
SmartStudyPlanner.Core/    Platform-free logic: scheduling, risk, parsing, storage, sync
SmartStudyPlanner.Tests/   xUnit tests
tools/                     Theme generator and research tools
docs/                      Architecture, specs, plans and reports
```

For more detail, read the [architecture overview](docs/architecture/overview.md) and the [documentation index](docs/README.md).

## Roadmap

The app is at version 1.5.0 and in active development.

| Status | Work |
|---|---|
| Done | Scheduling, risk analysis, analytics, focus sessions, on-device models, schedule optimizer |
| In progress | Two-way sync between your own devices over the local network. The merge logic exists, but devices cannot connect yet |
| Planned | Android companion app, better deadline recognition in Vietnamese text |
| Under consideration | Study groups and shared tasks |

The [system roadmap](docs/specs/system_roadmap.md) has the full list, and the [changelog](docs/CHANGELOG.md) records what shipped.

## Contributing

Bug reports and ideas are welcome in [Issues](https://github.com/PotatoMine725/Smart-Study/issues). To change the code:

1. Create a branch from `dev`, which is the working branch.
2. Build and test on Windows:

   ```powershell
   dotnet build SmartStudyPlanner.slnx
   dotnet test SmartStudyPlanner.Tests
   ```

3. Open a pull request into `dev`. CI must pass before it is merged.

`LightTheme.xaml`, `DarkTheme.xaml` and `SubjectPalette.xaml` are generated. Edit `design-tokens.json` and run `dotnet run --project tools/TokenGen` instead.

## License

Copyright 2026 PotatoMine725

Licensed under the [Apache License 2.0](LICENSE). You may use, modify and distribute this project, including commercially, as long as you keep the license and copyright notices.

The files in `.claude/skills/gitnexus/` come from [GitNexus](https://www.npmjs.com/package/gitnexus) and are not covered by this license. They remain under GitNexus's own terms (PolyForm Noncommercial 1.0.0).
