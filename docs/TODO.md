# TODO

Work still open. Decisions and finished work are in `worklog.md`.

## Size

- **Trimming.** A trial trimmed publish saved about 90 MB, but its window fails when WinUI is handed the list of
  tabs: the WinRT interop's interface tables for our own types are trimmed away (worklog section 91). It needs
  `CsWinRTAotOptimizerEnabled`, the classes WinUI receives (view models, collections) made `partial`, and a test
  run of the trimmed build, ideally the Gui tests against it. Vortice's SharpGen.Runtime gives two trim warnings,
  about COM callbacks into C#, which the app doesn't seem to use; check them.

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
- **A real install** hasn't been tried: the default worlds and their pictures, upgrading over an earlier version,
  and uninstalling from the Start menu.
- The Gui tests that move the mouse fail if the mouse is used during a run; rerun one alone before suspecting the
  code.

## Smaller loose ends

- **Interlaced PNGs:** Core's reader refuses them. The app still opens them through Windows' decoder, but a library
  user can't.
- **16-bit colour PNGs** round to 8 bits up to one level per channel differently from before Core read them. Only
  worth knowing if a texture looks fractionally different.
- **An occasional `PRI175` build error** (MakePri finding a resource file locked), seen right after editing app
  files; rebuilding fixes it. Not investigated.
