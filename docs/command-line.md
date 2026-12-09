# Command line (Mac)

The Mac app downloaded outside the App Store includes a command-line tool. The Mac App Store edition and the Windows
edition do not have it.

The app bundle includes `screenpet-cli`, which works on the same pets as the app (`~/Library/Application Support/ScreenPet`). A running app picks up changes immediately.

```sh
CLI=/Applications/Miploo.app/Contents/MacOS/screenpet-cli

$CLI prompt --sheet                    # print the one-image prompt (all eight actions)
$CLI import-sheet pet.png --preview-dir previews   # import every action from one image
$CLI import-sheet pet.png --exclude walk:5,6 --exclude fall:2
$CLI prompt walk                       # print the full prompt for one action
$CLI prompt run --follow-up            # print the short follow-up prompt
$CLI import sheet.png --action walk    # import a single-action sprite sheet
$CLI import sheet.png --action run --frames 8 --exclude 3 --scale 1.1 --preview check.png
$CLI exclude --action run --frames 2,7 # change which frames are left out (1-based)
$CLI status                            # print imported actions as JSON
$CLI remove --action sleep             # delete an action
$CLI pets                              # list the pets, one JSON line each
$CLI add-pet "Mia"                     # add an empty pet
$CLI import-sheet mia.png --pet "Mia"  # import into a pet other than the first
```

`import-sheet` reads an image with eight rows in the order walk, run, idle, sit, stretch, sleep, fall, petted and saves every row as its action, at the size it was drawn (if the walk row is not saved but a walk was imported before, the other rows are sized to that walk). It prints one JSON line per row: `saved`, then the frames kept, the frames `detected` and `usedEqualSplit` (true when the row was cut into six equal cells because ChatGPT drew a different number of frames), or the `reason` a row was skipped. After the rows it prints `{"action":"sleep","kept":true}` for each action imported earlier that this image did not replace: it stays in use, resized to match the new walk when the walk row was saved. `--exclude <action>:<frames>` leaves frames of one action out and can be repeated; `--preview-dir` writes one contact sheet per action, named after it. If the image does not have exactly eight rows, it prints `found <n> rows, expected 8; pass --rows to name them`, saves nothing and exits 1; `--rows walk,run,idle` names the rows top to bottom for a sheet with a different set of actions.

`import` prints one JSON line with the frames found and the scale used. `--frames` sets the expected count, `--exclude` leaves frames out, `--scale` overrides the suggested scale (not allowed for `walk`, which is always 1.0; change the overall size with Pet Size in the menu) and `--preview` writes a contact sheet of the frames.

**Choosing a pet.** `import`, `import-sheet`, `exclude`, `status` and `remove` work on the first pet in the list unless you pass `--pet <name>`; the exact name wins, otherwise the name matches ignoring case. A name that matches more than one pet ignoring case prints `the name '<name>' matches more than one pet: <names>; type the name exactly` and exits 1. A pet deleted in the app while a command runs is not re-created: the command prints `the pet '<name>' was removed; nothing was saved` and exits 1. Importing with no pets at all creates "Pet 1". An unknown name prints `no pet named '<name>'; pets: <names>` and exits 1 before anything is read or written. `prompt` is the same for every pet and takes no `--pet`. Quote names with spaces or apostrophes for your shell:

```sh
$CLI status --pet "Kedi'm Şans"
```

`pets` prints one line per pet in list order, `{"name":"Mia","hidden":false,"actions":["walk","run"]}`, and nothing when there are no pets. `add-pet <name>` adds an empty pet and prints `{"name":"Mia","added":true}`; it exits 1 with `the name must be 1-30 characters`, `a pet named '<name>' already exists`, `the name contains characters that cannot be used` or `at most 5 pets`. A command that waits more than about five seconds for the app or another command to finish with the pet list exits 1 with `the pet library is busy; try again`. Renaming, deleting, hiding and showing pets are done in the app, not on the command line. Importing into a hidden pet does not show it.

`--library <dir>` uses another pet library instead of `~/Library/Application Support/ScreenPet`, and `--root <dir>` uses a single pet folder with no library; `--root` cannot be combined with `--pet` or `--library`.
