# TODO

Work agreed but not started. Decisions and finished work are in `worklog.md`.

## Open a world as it was saved, and cancel generating

Opening a world file should show the world as it was when saved, not only fill in its settings. Today opening
restores every setting into the tab (`WorldTab.OpenAsync`) but builds nothing: the globe stays empty until
Generate is pressed. To check first: whether any setting doesn't come back as saved.

- **Generate on open**, with the saved settings, camera and view options (texture, relief, layer).
- **Cancelling** goes with it, since opening would now start the slow part by itself: a high-resolution or
  procedural world takes a while and can't be stopped today. Generating needs a cancellation token through
  `WorldGenerator`/`ApplyMaps` and the procedural stages. It's cancelled by:
  - **Cancel** beside the progress bar, and Esc (World > Cancel generating, from the menu plan in the worklog,
    section 44);
  - closing the tab, or opening another world in its place;
  - starting another Generate, which today only ignores the earlier one's progress while it runs on.
- **After cancelling,** the tab keeps its settings and shows no world (or the last one it built), and can be
  generated again.
