# TODO

Work still open. Decisions and finished work are in `worklog.md`.

## The NuGet package

- **Publish Platosphere.Core to nuget.org.** Nothing has been pushed.
- **Optional:** a public API baseline (`PublicApiAnalyzers`), to catch accidental API changes before 1.0.

## App features (worklog section 50)

- The settings panel toggle.
- A theme choice.

## Testing

- **The file dialogs** (Open, Save As, Export) have no automated tests: click through them by hand now and then.
- The Gui tests that move the mouse fail if the mouse is used during a run; rerun one alone before suspecting the
  code.

## Smaller loose ends

- **The occasional `PRI175` / `WMC0601` build error in the app project** (worklog section 94): not fixed. WMC0601
  is the XAML compiler missing its edited copy of App.xaml in `obj`; building again gets past it. The suspect is
  VS Code's background builds in the same folders. One likely contributor is fixed: the app no longer builds
  against two different copies of Core depending on how it's built. Next time, note what ran just before (an
  edit, a branch switch, VS Code reloading) and keep the `obj` folder for a look before rebuilding.
