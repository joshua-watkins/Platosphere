# TODO

Work still open. Decisions and finished work are in `worklog.md`.

## The NuGet package

- **Publish Platosphere.Core to nuget.org.** Nothing has been pushed.
- **Optional:** a public API baseline (`PublicApiAnalyzers`), to catch accidental API changes before 1.0.

## App features (worklog section 50)

- Rename and Duplicate world.
- Copy view.
- Export as image.
- The settings panel toggle.
- A theme choice.
- A keyboard shortcuts list.
- Right-click menus.

## Testing

- **The file dialogs** (Open, Save As, Export) have no automated tests: click through them by hand now and then.
- The Gui tests that move the mouse fail if the mouse is used during a run; rerun one alone before suspecting the
  code.

## Smaller loose ends

- **The occasional `PRI175` / `WMC0601` build error in the app project:** probably fixed by building the installer's
  copy of the app after the everyday one (worklog section 94), but it couldn't be reproduced to prove it. Remove
  this once a few weeks pass without it.
