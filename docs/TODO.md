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
- **The installed app** works, trimmed, with the default worlds (tried on 2026-12-19). Not yet tried on a real
  install: upgrading over an earlier version, and uninstalling from the Start menu.
- The Gui tests that move the mouse fail if the mouse is used during a run; rerun one alone before suspecting the
  code.

## Smaller loose ends

- **Interlaced PNGs:** Core's reader refuses them. The app still opens them through Windows' decoder, but a library
  user can't.
- **16-bit colour PNGs** round to 8 bits up to one level per channel differently from before Core read them. Only
  worth knowing if a texture looks fractionally different.
- **An occasional `PRI175` build error** (MakePri finding a resource file locked), seen right after editing app
  files; rebuilding fixes it. Not investigated.
