# TODO

Work agreed but not started. Decisions and finished work are in `worklog.md`.

## Recent worlds as a row of previews

The start panel's **Recent** list becomes a horizontal row of cards, scrolling sideways. Each card shows a preview
image of the world with its name along the bottom, and opens it when clicked.

- **Previews:** a picture of the globe as last seen: a snapshot of the view, taken when the world is saved (and
  perhaps when its tab closes). Kept where? Either in the world file itself (a `.ppw` entry, an element in a
  `.pxw`) or in a cache in the data folder keyed by path; the cache needs no format change but loses the picture
  when the file moves.
- **The default worlds** (`pub\Worlds`) need previews of their own, shipped with them.
- **Without a preview** (a world saved before this, or one never generated), a placeholder: the Latitudes logo or
  the base solid.
- **Keep what the list does now:** Remove (today an × per item), the folder as a tooltip to tell apart worlds with
  the same name, and keyboard and screen reader access.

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
