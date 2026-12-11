# Changelog

All notable changes to this project are documented here.
This project follows [Semantic Versioning](https://semver.org/).

## [4.18.0] - 2026-12-11

### Fixed
A review of every function, file by file, found these. Each one has a
test that reproduces it, where it lives in the core.

- **Emptying a note while typing deleted it**, and everything typed
  after the pause was lost. The automatic save no longer deletes; an
  empty note is only removed when you leave it.
- **A note deleted from the search list stayed open** and kept taking
  text that went nowhere. The editor now lets go of it.
- **A failed history save was taken as done.** If the antivirus or a
  backup held `historial.json` for a moment, those copies were lost at
  shutdown. It now stays pending and is retried.
- **If another program held the clipboard for a moment, that copy was
  lost.** It is now read again up to three times.
- **Pasting after opening the panel from the tray icon** went to the
  window of the last shortcut use, which could be a chat from an hour
  ago. It now copies and tells you to paste.
- **With four or more pinned entries, repeated copies and Snipping Tool
  captures were stored twice again**: pinned entries used up the window
  that detects repeats.
- A new copy could land below older ones when a pinned entry sat lower
  in the list.
- A read-only session (the one that protects your data when Windows
  redirects pastepad's folder) still deleted image files.
- Enter in the search box pasted the first saved text in storage order,
  which in grouped Saved could be hidden in a folded group, instead of
  the highlighted card.
- With a screen open (New text, Appearance), reopening the panel sent
  your typing to the hidden search box, Appearance could be opened twice
  on top of itself, and hiding the panel emptied a multi-selection that
  was waiting for "Delete?".
- A search still waiting when the panel hid rebuilt the list in the
  background, undoing the memory release.
- Swapping two folder names, or renaming a folder to the name of one
  being removed, failed in "Edit folders".
- Restarting after an update with a data folder ending in `\`,
  containing a tab, or with an empty argument reopened on the wrong
  folder.
- Notes edited across a daylight-saving change could sort in the wrong
  order.
- A line break split across two formatting runs became two lines.
- Bullets and numbering took a year at the start of a line ("2026. ")
  for a list number and deleted it.
- A saved text made only of spaces was counted as deleted in the folder
  editor although nothing was touched.

### Changed
- **New text, Edit text, Appearance, the folder editors and the
  confirmations are screens of the panel, not boxes floating on it.**
  They fill the panel edge to edge below the header and grow and shrink
  with it. Until now they were dialogs drawn as a box inside the panel,
  sized once when they opened, so stretching the panel left them as
  they were. Escape still cancels.
- **The text editor has the colour of the panel** with a thin line
  around it, instead of a white box. Text saved in the default black
  is shown in the theme's text colour and saved as black again, so it
  still pastes black into Word and Outlook.
- **A simpler formatting bar for saved texts:** bold, italic,
  underline, bullets, numbering and clear formatting — the same as for
  notes. Font, size, colour and indent are gone; text that already has
  them keeps them.
- **The selected card is shown by a lighter background**, not by a white
  outline, and the system's white focus rectangle is gone too.
- **The list is handed over in one go** on each refresh instead of card
  by card, which made it re-lay itself out up to eighty times; and the
  search waits until you stop typing instead of rebuilding the list on
  every letter.
- Deleting the last card with Delete leaves the one above it selected,
  instead of jumping back to the top of the list.
- What the panel shows for each tab and search, how saved texts are
  grouped, which card stays selected after deleting, and what happens to
  a note when it is saved are now rules in the core with their own tests
  (146 to 179 with the fixes above), not code inside the window.
- `docs/ARQUITECTURA.md` explains how pastepad works inside: the pieces
  and how they talk, the threads, what happens step by step when you
  copy, open the panel, paste, write a note, save and close, and where
  to change each thing. The large files were split by topic.
- Every build, and every release before it is packaged, now starts the
  published program and checks that it gets to "ready" with no failure
  in the log.
- The folder menu is aligned to the left. It reserved room for a check
  mark on every item, which pushed all the names towards the middle;
  the current folder is now shown in bold.

## [4.17.0] - 2026-12-11

**The panel looks and behaves like Win+V, and pastepad weighs much less
on a work machine.** The look was asked for as
"lighter, with fewer visual effects, flat", with a screenshot of the
Windows clipboard panel as the reference. This version also carries
everything prepared for 4.16.0, which was never published.

**Copying a screenshot wrote two uncompressed 9 MB files, and nothing in
the log said so.** On a work machine every one of those files is scanned
by the antivirus, and that cost shows up under the antivirus, not under
pastepad.

### Changed
- **Flat, no Mica.** A solid background in the neutral greys Windows 11
  uses, corners of 4 and 6 px instead of 12 to 20, and no accent fills:
  the accent is left for the tab underline and the text actions.
- **Cards like Win+V's.** The copied text itself in up to two lines,
  the three-dot menu always visible top right, and the pin bottom right.
  The selected card has a 2 px border in the text colour.
- **The pin is pressed on the card.** Until now pinning lived only in the
  three-dot menu.
- **Copied images show a thumbnail**, decoded at the size it is shown and
  only for the cards on screen.
- **Tabs are icons with an underline**, and their names are in the
  tooltip and the screen-reader name.
- **No footer bar.** Clear all, Select, New and the folder options are
  text actions next to the section title, where Win+V puts Clear all.
- The shortcut in the header is drawn as separate keys.
- Saved texts show their name and, below it, the start of what will be
  pasted.
- **Notes stay inside the panel.** A note opens on a sheet in the colour
  of the note, with its formatting bar underneath. Leave it open, call
  the panel with the shortcut, and you are back in the note with the
  cursor where you left it. Separate Sticky Notes-style windows were
  tried while preparing this version and dropped: they were not what was
  asked for.
- **Notes are saved when you stop typing**, when you go back to the list,
  switch tab, hide the panel or close pastepad — not on every key. The
  old board rewrote the whole `notas.json` on each keystroke, and every
  one of those writes was scanned by the antivirus.
- **Lighter.** The list no longer animates its cards in on every refresh,
  menus open without animation, and the panel appears and disappears
  without the Windows fade. With the panel hidden, a copy no longer
  rebuilds the list nobody is looking at, and the history save no longer
  wakes the program every 3 seconds forever: it is scheduled only when
  something was copied. The garbage collector runs without its
  background thread.
- **Memory is let go when pastepad is not in use.** Hiding the panel
  drops its cards and image thumbnails, which were rebuilt on the next
  open anyway. Two minutes after hiding it, the search index (a
  normalised copy of every text) is dropped and the memory left over —
  converting a 4K screenshot leaves up to 33 MB behind — is compacted
  and handed back to Windows. Each clean-up leaves a line in
  `errores.log` with the before and after.
- **Images are stored as PNG instead of BMP**, usually a tenth of the
  size. If Windows cannot convert one, it is still saved as BMP rather
  than lost. Old `.bmp` entries keep working.
- Pasting an image puts a PNG on the clipboard next to the DIB, which
  Office and browsers prefer.
- **Copied text is read up to the 200,000-character limit and no
  further.** Before, the whole text was turned into a string and then
  cut, so copying a full Excel column could briefly take hundreds of MB.
  The program that copied still has to produce the text; that part does
  not depend on pastepad.
- Every copied image now leaves a line in `errores.log`: its size, the
  PNG size, what it arrived as and how long it took, or that it was a
  repeat. Text cut at the limit is logged too.
- 122 tests to 147.

### Added
- **Six note colours**, chosen from the note's three-dot menu. The card in
  the list shows the colour as a strip.
- **Keyboard like Win+V:** Delete removes the selected card and keeps the
  next one selected, Ctrl+P pins, Up from the first card goes back to
  the search box, typing with a card selected searches, and Ctrl+1, 2
  and 3 switch tabs.
- **Right-click, the menu key and Shift+F10** open the card's menu.

### Fixed
- **The same image is no longer saved twice.** Snipping Tool and others
  put a capture on the clipboard in two rounds a second apart, and each
  round counted as a new copy. Duplicates were already skipped for text,
  never for images. Images are now compared by their decoded pixels, not
  by the bytes that arrived, because the two rounds need not carry the
  same header. The fingerprint is stored with the entry, so a restart in
  between does not turn one capture into two.
- **Images saved as BMP had their pixels in the wrong place** whenever
  the clipboard DIB carried colour masks or a palette: the pixel offset
  was hard-coded to 54. It is now worked out from the header.
- **A frozen session still wrote images.** Everything else stops when
  the session is frozen because pastepad is not looking at the user's
  real folder; images went around that check.

## [4.15.0] - 2026-09-10

### Added
- **Notes can be formatted**: bold, italic, underline, bullets, numbering
  and clear formatting, on a short bar above the note. No font, size or
  colour pickers — a note never leaves pastepad, so choosing a typeface
  for one buys nothing; marking what matters and making lists does. The
  long bar stays where it earns its place, on saved texts, which do
  travel to Word and Outlook.

  Underline is here even though it was taken off the saved-text bar. It
  was taken off there because it added nothing to text about to be pasted
  into another program, and a note is pasted into none.

### Changed
- Notes are stored the way saved texts are, as formatted fragments. A
  `notas.json` written by 4.14.0 or earlier still opens: its plain text
  becomes one fragment, and the file is rewritten in the new shape
  without the old key, so the same content cannot exist in two places
  that disagree. There is a test that fails loudly if this ever breaks —
  the alternative is a user updating and finding an empty scratchpad.
- Editing a note from its three-dot menu opens the same board that
  clicking it does. Two ways in, one editor.
- 120 tests to 122.

## [4.14.0] - 2026-09-10

**The notes looked wrong, and the reason was a style they should never
have inherited.**

### Fixed
- **A note card showed one line and half a card of empty space.** The
  preview was built with several lines and the card was told to draw
  them, but it borrowed the row style, which sets `MaxLines` to 1 and
  turns wrapping off — right for a row, the opposite of right for a
  card. Four-line notes were shown as one line.
- **Cards were two different colours.** The selected one was painted at
  full strength and the rest faded, which read as two kinds of note
  rather than one selected note. They are all the same colour now, and
  the selected one is marked with a border, which says "this one" without
  saying "this is different".
- **The open note was a dark box inside a yellow card**, with white text
  that could not be read once the box went away. A `TextBox` brings its
  own background and its own text colour per state and they beat anything
  set from outside; the same brushes the search box already turns off had
  to be turned off here too.

### Changed
- The date sits at the top right of the card, where the eye is not
  reading, instead of at the top left where the text starts.
- Cards grow with what they hold instead of being a fixed height, so a
  two-line note is a two-line card.
- **A ✓ closes the note** and returns to the list. It does not say
  "Save", because saving already happened on every keystroke — a button
  promising to save what is already saved teaches you to distrust the
  rest.

## [4.13.0] - 2026-09-10

**Notes became a scratchpad you summon.**

### Added
- **A note now opens inside the panel and stays open.** Click one, write
  in it, hide pastepad with your shortcut — and the next time you summon
  it, that note is still open, with the cursor in it and everything you
  wrote. No Save button: it writes on every keystroke, because something
  you call with one shortcut and dismiss with another cannot depend on
  remembering to save.
- **Notes can be named**, and in the Notes tab the search box finds them
  by that name. The name outweighs the body, so calling a note by its
  name puts it first even when those letters appear inside ten others.
  Notes still stay out of the general search: everything that shows up
  there can be pasted, and a note cannot.
- **The search box stays visible while a note is open.** Searching covers
  the note without closing it, and clearing the box brings it straight
  back as it was.
- A note left completely empty deletes itself, so starting one and
  changing your mind leaves nothing behind.

### Changed
- 113 tests to 120.

## [4.12.0] - 2026-09-10

### Changed
- **Notes are cards now, not rows.** A row shows one line, and a quick
  note does not fit in one: two notes that begin the same way — the same
  heading pasted from the same console — looked identical in the list and
  you had to open both to tell them apart. A card shows the date and the
  first few lines, so they are told apart at a glance. Measured on two
  notes sharing their first three lines: one card ends in `334716554232`
  and the other in `999999999999`.

  The card uses your accent colour as its background, with the text
  colour the palette already has checked for contrast against it.

## [4.11.0] - 2026-09-10

### Added
- **A Notes tab**, for things you write down rather than things you
  paste. Like Windows' quick notes: you write one, you read it, you
  delete it. **Nothing in it can be pasted** — clicking a note opens it
  to edit, and its menu offers Copy, Edit and Delete but not Paste.
  Notes live in their own file, so nothing you jot down can leak into
  the lists that exist to be pasted somewhere else.
- The most recently touched note sits at the top.

### Fixed
- **Templates could not be pasted into Outlook.** Before every paste,
  pastepad released Shift and Alt in case the shortcut used them — but
  it released them whether or not they were held, so a shortcut like
  `Ctrl+Q` still sent an Alt key-up that nobody had pressed. Windows
  turns a lone Alt release into a menu command: the documentation says
  `DefWindowProc` sends `WM_SYSCOMMAND` with `SC_KEYMENU` when the ALT
  key is released. Outlook answered by lettering every button on the
  ribbon, and the `Ctrl+V` that followed went to the menu instead of the
  message. Now only keys that are actually held get released, and
  `Ctrl` goes down first so that releasing Alt is never a lone release.

### Changed
- Inside Saved, the group that was called **Notes is now called Texts**.
  Otherwise a tab and a group would share a name while meaning different
  things — one pastes, the other does not. The type is still `nota` in
  the file, so nothing needs rewriting.
- 99 tests to 107.

## [4.10.0] - 2026-08-15

### Changed
- **A saved bookmark opens again when you click it.** Saving an address
  as a bookmark means "I want to visit this", not "I want to type this",
  and 4.4.0 took that away along with the fault it was fixing.

  Both cases now live together, because what decides is the **type**, not
  whether the text looks like a link:

  | | Click | Three-dot menu |
  |---|---|---|
  | Saved bookmark | Opens the browser | Copy, Paste, Open |
  | Address in the history | Pastes | Copy, Paste, Open |
  | Note, email, template, prompt | Pastes | Copy, Paste |

  A copied address still pastes — that was the 4.4.0 fault and it is not
  coming back. And a saved address you would rather paste than open just
  needs its type changed to Note.

  **Paste in the menu still pastes, bookmark or not.** That is the exact
  trap 4.3.0 fell into: the four paths that lead to pasting all went
  through one place, so the menu entry saying "Paste" opened Chrome.

### Internal
- **Every row was scanning its whole text twice.** Working out whether it
  is a link and whether it carries `[[fields]]` was done once for the
  row, and then again inside the type deduction — up to eighty times per
  opening, and again on every keystroke in the search box. Saved rows
  also rejoined all their formatting fragments into one string a second
  time. Now the work is done once and reused.
- **Brushes of the same colour are shared** instead of one new object per
  call, of which each refresh asks for dozens.

  Measured honestly: **neither of these moved the panel's opening time.**
  With eighty long entries the median went from 20.3 ms to 19.3 ms, which
  is noise — the cost there is the window system, not our arithmetic, as
  the analysis had already said. They stay because doing the same work
  twice is worth removing on its own, not because they made anything
  faster. Whether they help while typing in the search box was **not
  measured**, so nothing is claimed.

## [4.9.0] - 2026-08-14

**Opening the panel could take five and a half seconds, and nobody knew.**

### Fixed
- **The call that steals the foreground could block for seconds, and it
  sat in the middle of the path that has to be instant.** Measured
  against a window whose UI thread was deliberately busy:
  `SetForegroundWindow` took **5,399 ms** — and then returned false. The
  cause is documented: attaching to the other window's thread means
  "keyboard and mouse events received by both threads are processed in
  the order they were received", so pastepad queues behind whatever that
  program is doing.

  This is not a laboratory case. On a work machine loaded with corporate
  security agents, the program in front is busy far more often, which is
  exactly why the same panel opens in 18 ms one time and 163 ms the next
  with no pattern.

  The call is not removed — without it the panel comes up visible but
  without keyboard focus. It now has a fast path in front of it: ask for
  the foreground **without attaching to anyone**, which is allowed
  because pastepad was just woken by a global hotkey, and only fall back
  to the old path if Windows refuses. Measured in the same test:
  **5,604 ms to 35.7 ms**.
- **Pasting waited 60 milliseconds every single time, for nothing.** That
  number was written by hand to let the focus settle. Measured, the
  target window was already in front when the wait began, so all 60 ms
  were thrown away — and on a loaded machine the same fixed number could
  just as easily be too short, sending the Ctrl+V before the target could
  receive it. It now waits until the window really is in front, and pastes
  then. A whole paste went from about 130 ms to **73.9 ms**.
- **Opening the panel rebuilt the list twice** whenever the previous use
  had left something in the search box: clearing it fires the same
  refresh that the next line then calls again. Up to 80 rows built for
  nothing, on the path that has to be instant.

### Changed
- **The publisher is now `Josemgu`**, the GitHub account, instead of a
  full legal name — in the installer, inside the executable's
  `CompanyName`, and in both READMEs. Note this does not rewrite what is
  already published: releases up to 4.8.0 carry the old value, and so
  does every git commit.

### Fixed in the instrumentation itself
Both of these were making the logs lie, which is worse than not measuring.

- **Opening and closing quickly inflated the drawing figures.** Several
  timers piled up waiting for the same frame and all reported at once:
  three lines eight milliseconds apart claiming 588, 322 and 200 ms. None
  were true, and figures like that send you hunting for slowness that
  does not exist. Only the opening actually on screen is timed now.
- **The idle counter measured the wrong thing.** It counted any activity,
  and copying anything reset it — so someone working normally always
  looked "just used". One line said "0.5 min idle" with eight minutes of
  clock between it and the previous open. The log now reports both:
  minutes since the panel was last opened, which is what predicts a slow
  open, and minutes since anything happened at all.

## [4.8.0] - 2026-08-14

### Fixed
- **pastepad no longer changes your shortcut without telling you.** If
  the combination you picked is already taken by another program,
  `RegisterHotKey` refuses it — error 1409 — and pastepad quietly fell
  back to the factory one and carried on. Nothing was shown, because the
  fallback had worked. You keep pressing your shortcut forever, nothing
  happens, and the keystroke goes through to whatever program is in
  front, which is the giveaway that pastepad never received it.

  This is common on a work machine, where more programs compete for
  combinations. It now says so **through the tray icon**, naming both the
  one that was taken and the one being used instead. It cannot be said in
  the panel alone: the panel is opened with the shortcut, so the person
  with the problem is exactly the one who cannot reach the message
  explaining it. Clicking that same icon opens the panel to change it.
- **Updating over a running copy now closes it first, properly.** The
  installer used to hand you Windows' own "Preparing to Install" page,
  which lists pastepad and asks whether it may close it. That is a
  question with one correct answer, and choosing "do not close the
  applications" replaced the files underneath a copy that was still
  running — which is why installing over an existing version did not
  behave like a clean install.

  pastepad is now closed before Setup even looks at which files are in
  use, so that page never appears. It is closed through the same door
  Windows uses when shutting down, so it flushes what it has not written
  yet, releases the global shortcut and removes its tray icon, rather
  than being killed. When the installation finishes it is reopened
  without asking, including on a silent install: you did not close it,
  and what you asked for was an update.

## [4.7.0] - 2026-08-14

**pastepad will no longer start empty and act as if that were normal.**

### Fixed
- **If pastepad's files are being served from somewhere other than where
  it asked for them, it now says so and refuses to write.** This is the
  fault that had been open since 4.0.1 as *"one instance started unable
  to read or write its folder and, on closing, saved an empty history
  over the real one. Not reproduced."* It reproduced, and the cause is
  known now.

  When another packaged application launches pastepad, pastepad inherits
  that application's container and Windows redirects everything under
  `%LOCALAPPDATA%` into `…\Packages\<package>\LocalCache\Local`. pastepad
  works out its path correctly, believes it is reading it, and is in fact
  reading and writing a copy. Open it later from its own shortcut and
  **the history and the saved texts are gone** — while on disk they are
  untouched. That is what happened on 14 August 2026, and starting from
  scratch without a word is what turned an accident of the environment
  into "it deleted everything".

  At startup pastepad now writes a probe into its data folder and asks
  Windows where that file actually landed. If the answer is not where it
  asked, the session goes read-only for good: **nothing is written, in
  any file**, the reason is logged with both paths, and the panel opens
  with the explanation instead of an empty list.

  Three things had to be measured to get this right, and two of them
  looked correct and were not:
  - **Package identity does not detect it.** `GetCurrentPackageFullName`
    returns `APPMODEL_ERROR_NO_PACKAGE`: the child process inherits the
    file redirection but not the identity. Tried first, and it never
    fired.
  - **A directory handle does not either.** The folder resolves to
    itself; only a file reveals the redirection.
  - **The file has to be freshly written.** Redirection is copy-on-write,
    file by file, so a file that was already there resolves to the real
    path until somebody writes it.

  The guard is a single probe at startup, created with `DELETE_ON_CLOSE`
  so Windows removes it even if the process dies holding it.
- 94 tests to 99. The five new ones fix the guarantee that matters: a
  frozen session writes nothing — not the preferences, not the deferred
  history dump, and not the things saved instantly like pin, delete and
  empty, which is what the person actually did on purpose.

## [4.6.0] - 2026-08-14

**Two things that failed in silence.** One you could see and not believe,
the other you could not see at all.

### Fixed
- **The panel no longer appears half-drawn.** Reported from real use: the
  first time it opened, the header came up empty — no shortcut label, no
  buttons — and the next time it was fine. Measured, it was neither the
  header nor the title bar: at the instant the window appeared, content
  was missing **everywhere**, about 5,500 painted pixels out of the
  36,500 a finished panel has, filling in over roughly 150 ms. Normally
  you never notice. With the machine busy it stretches far enough to look
  like something is missing.

  The panel is now composed once at startup, off screen and without being
  activated, so the first time you actually open it is no longer the
  first frame it has ever drawn. Measured over six runs under load: the
  panel is complete at the instant it appears — 6,562 header pixels and
  36,518 in the body, identical at 0 ms and at 300 ms, where before those
  were about 800 and 5,500. **Opening costs nothing extra**, because the
  work happens at startup, which stayed at 467–493 ms.
- **The warning you could never read.** When pasting, the panel hides
  before the focus is handed back, so on the rare occasion that handing
  it back failed, "Copied, but I could not return to the previous window"
  was painted onto a window that was already hidden. You were left with
  the text copied, not pasted, and no idea why. It now comes from the
  tray icon, which is the only place that can reach you when the panel is
  not in front of you. Same for a link that fails to open.
- **A warning could also come back stale.** Because those messages were
  written to a hidden panel, the next time you opened it — possibly half
  an hour later, next to something unrelated — the red bar was still
  there. Warnings are now held the same way the new-version notice
  already was, and closing the panel marks one as read.

## [4.5.0] - 2026-08-14

### Added
- **AI prompts are the fifth type**, next to bookmarks, templates, emails
  and notes. Asked for by someone who keeps prompts as part of how they
  work: mixed in among the notes they cannot be found, and they are among
  the things most often reused word for word.

  Like emails, this one is never guessed. A prompt is ordinary text, and
  where an email at least has an @ to grab at, a prompt has nothing —
  which is precisely why it has to be picked by hand. A prompt with
  `[[fields]]` is still proposed as a template, and that is right: what
  decides whether you get asked before pasting is the text, not the type.
  Move it to prompts and it still asks for its fields.
- **The first frame of the panel now leaves a line in the log**, once per
  run: the measured size and colour of the shortcut label and of the
  close button, the resolved theme, and whether the title bar is
  extended. It exists because of a fault reported from real use — the
  first time the panel opens, the header sometimes appears unpainted, and
  the next time it is fine — that no automated check can see, because the
  accessibility tree has the elements both times. It is only visible by
  looking at pixels, and by then it has passed.

  What that line already ruled out: the row is laid out correctly at the
  first frame (label 49×15, close button 20×20) and its colour is opaque
  and visible, so neither "it never got laid out" nor "the theme resolved
  late" is the explanation. Measuring the whole window rather than the
  header strip showed the first frame is partially painted **everywhere**,
  not just in the header, which also rules out the title bar being at
  fault. The severe form did not reproduce in 12 attempts under load or 8
  without, so nothing was changed to chase it: see the note in the report.
- 90 tests to 94.

## [4.4.0] - 2026-08-13

### Fixed
- **A link could not be pasted anywhere.** Copying a web address and
  trying to drop it into a field did nothing: the row behaved like a
  button and opened the browser. Opening was deliberate; what was not is
  that all four routes to pasting went through the same place — the
  click, Enter from the search box, and **Paste** and **Paste without
  formatting** in the row menu. So the entry labelled Paste opened
  Chrome. Clicking now pastes, like every other row, and opening moved
  to where it cannot be mistaken for pasting: **Open in browser**, at the
  top of the row menu. Verified end to end against Notepad.

### Added
- **You choose what a saved text is**: bookmark, template, email or
  note. pastepad proposes the one that fits what you wrote — a whole URL
  is a bookmark, `[[fields]]` make a template — and stops proposing the
  moment you touch the drop-down. It sits on the same line as the Name
  label, which costs 13 pixels of dialog height rather than the 40 a row
  of its own would take; measured at the default 380×560, Save and
  Cancel keep all 32 pixels with 42 to spare, and at the 340 minimum
  they sit below the fold exactly as they already did in 4.3.0, measured
  side by side.
- **Emails are the fourth group**, and the one that could never be
  guessed: a message body is ordinary text and there is nothing inside
  it that separates it from a note. Five email bodies used to be five
  more notes. pastepad never proposes this type on its own — offering it
  because the text contains an @ would turn every note that mentions an
  address into an email.
- What you pick is only written to `snippets.json` when it contradicts
  what would have been deduced anyway, so opening a saved text and
  pressing Save cannot give it a `tipo` key it did not have. Note this
  covers the type key only: re-saving a text still normalises its line
  breaks to `\r\n`, which is the repair 4.0.1 introduced and which grows
  a file written before it by one byte per line, without touching a
  character of the content.

### Changed
- **The installer now says when it found an existing copy.** It always
  replaced rather than duplicated — that is what the fixed AppId is for
  — but it never said so, so installing 4.4.0 over 4.3.0 looked exactly
  like a first install: no way to tell whether you were updating or
  duplicating, and no word on whether your saved texts survived. It now
  reads the installed version first and offers to update to this one,
  saying up front that the history, saved texts, shortcut and
  preferences are kept because they live in a separate folder. Installing
  the same version again is offered as a reinstall, and installing an
  older version over a newer one says so instead of doing it quietly.
  Nothing is asked during a silent install, where a message box would
  wait forever for someone who is not watching.
- **The startup entry is no longer the only way pastepad comes back.**
  There is now also a logon task, registered by pastepad itself without
  needing administrator rights, and delayed half a minute so the registry
  entry wins whenever it works. Both are removed when you turn off
  "start with Windows".

  This follows a machine where pastepad did not start after a reboot and
  left nothing to read. The registry entry was correct, pointed at an
  executable that exists, was not disabled in Task Manager, and Windows
  did process that key on that boot — OneDrive, another entry in it,
  started 15 seconds after explorer. pastepad left no line in either log
  and no crash report, so the process either was never created or died
  before its first instruction, where the .NET host fails silently. The
  cause is still unknown; the second route means it no longer has to be
  found before the program comes back.
- **Every start now records how long Windows had been running.** Until
  now pastepad could only log the starts that happened, so a startup that
  did not happen left nothing behind — which is exactly what made the
  fault above impossible to diagnose. A few seconds means Windows opened
  it; nine hours means you did, and the autostart failed.
- **The shortcut is now timed along its whole path**, in three parts:
  how long the keypress waited in the queue, how long the panel took to
  ask for its window, and how long until it was actually drawn. The old
  figure covered only the middle one and read 25 ms while the panel felt
  slow, because neither the wait before it nor the first frame after it
  was being counted. Each line also records how long the program had been
  idle, so the numbers can be split into "just used" and "left alone for
  ten minutes".
- 79 tests to 90.

## [4.3.0] - 2026-08-13

### Added
- **Any saved text can be given a name**, not just bookmarks. Leaving it
  blank behaves as before and the first line is used, so saving two
  sentences still takes no extra typing. It matters when you build a
  library rather than jot things down: five email bodies that all open
  with "Hi team," are five identical rows, and the folder tells you they
  are bodies without telling you which is which.

### Fixed
- **The Save and Cancel buttons could end up half below the fold** in the
  New dialog, at the default panel size, once the name field appeared —
  which until now only happened when what you typed was a link. The
  dialog was handing the leftover height to the text box first and the
  buttons last. Measured on 4.2.0: 19 pixels of button instead of 32.
  Making the name field permanent would have turned that from a corner
  case into the normal one.

### Changed
- The writing box in the New dialog shows 140 pixels at a time instead of
  180. That is what the name field costs, and the box scrolls inside
  itself, so it is a change in how much you see at once rather than in
  how much you can write. Measured at four panel heights: the buttons now
  stay whole at every size except the 340-pixel minimum, where they sit
  below the fold exactly as they already did.
- 78 tests to 79.

## [4.2.0] - 2026-08-13

**Updating pastepad no longer costs you the clipboard you just copied,
and no longer leaves it closed.** Both of those were happening, and
neither said anything.

### Fixed
- **pastepad did not come back after being updated.** Installing over a
  running copy left it installed and shut down — no shortcut, no capture,
  nothing on screen to say so. Windows will only reopen a program that
  asked to be reopened, and pastepad never asked. Measured with the same
  API the installer uses: `bRestartable` was `False`.
- **Up to three seconds of copies were lost every time.** The history is
  written every few seconds rather than on every copy, and the only thing
  that forced it out was quitting from the tray. An installer closing
  pastepad — or Windows shutting down — took whatever had not been
  written yet. It now saves when Windows warns it, which it did not hear
  before: the window that handles the shortcut is a message-only window,
  and those cannot be enumerated, so the warning never reached it. A
  second window, never drawn and never in Alt+Tab, listens for it.
- What happened on an update depended on **whether the panel happened to
  be open**. With it tucked in the tray Windows classified pastepad as a
  program with no top-level window; with it open, as a normal one. Same
  program, two behaviours, decided by where you left it.
- **`--datos` rewrote the real autostart entry.** The option exists to
  test without touching your installation, and it kept every test run's
  data separate while pointing Windows' startup entry at a build that
  would be gone the next day.

### Changed
- 74 tests to 78.

## [4.1.0] - 2026-08-13

**This is the last version you have to install by hand.** From here on
pastepad checks for new releases and tells you inside the panel. If you
are coming from 4.0.0, you are carrying six faults, two of which
destroyed text without saying so.

### Added
- **A whole folder can be edited at once**, as one note per line, in the
  same box used to add them. Removing a hundred notes out of three
  thousand took a hundred trips through search, menu, edit and save; now
  it is one edit and one Save. Lines you did not touch keep their
  original note, so a bookmark keeps the name you gave it and a
  formatted note keeps its formatting. Notes that span several lines are
  left out and left whole, and the dialog says so. Before saving you are
  told how many notes will disappear, and backing out returns you to
  what you had typed.
- **A formatting bar for saved texts**: font, size, bold, italic, ten
  text colours, bullets, numbering, indent and clear formatting. The
  data format already carried all of it and the RTF that reaches Outlook
  and Word already understood it — there had simply never been a way to
  set it.
- **A notice when a new version is out**, shown inside the panel with a
  link to the release. It can be turned off under Appearance. Nothing is
  downloaded or installed on its own: that stays a decision you make.

### Fixed
- Text fields drew their focus underline in Windows' accent colour
  rather than the one you picked. A mint-accented app was showing 491
  pixels of orange.
- Colours were lost when reopening a formatted text, because the editor
  was loaded before the dialog was on screen.
- Right-clicking a folder did nothing on the drop-down and offered only
  rename and delete on the chips.

### Changed
- 51 tests to 74.

## [4.0.1] - 2026-08-13

The first day of real use turned up three faults, and measuring them
turned up three more. Two of the six destroyed text without saying so.

### Fixed
- **Editing a saved multi-line text kept only the first line.** Opening
  the editor and pressing Save — without touching anything — cut a
  100-line note from 5290 characters to 77. The cause was the order of
  two lines in an object initialiser: a WinUI `TextBox` with
  `AcceptsReturn` still `false` truncates whatever is assigned to
  `Text`, and `Text` came first. This is also the whole of the reported
  "a long text isn't visible when you edit it".
- **Saving recalculated the title from the first line**, so opening and
  saving a bookmark wiped the name it had been given.
- **Line breaks were read as `\n` when a `TextBox` returns `\r`.**
  Pasting 60 lines and choosing "one note per line" produced a single
  note holding all of them, and saved text reached other applications
  as one line.
- **Long text pushed the dialog buttons off screen** with no way to
  scroll to them. The body is now a grid: the footer keeps its place
  and the text box scrolls inside itself.
- **Folders could not be edited.** The Python version had that dialog
  and it was not ported. Rename and Delete were also unreachable while
  "All folders" was selected, which is the default.
- **A secondary button was white on white in the light theme**, since
  `Elevado` and `Tarjeta` are both `#FFFFFF` there.

### Added
- Bookmarks can be given a name. The field appears only when what you
  typed is a link, and left blank the URL is still used, so nothing
  ends up untitled. Searching a bookmark by URL was the only option
  before.
- Saved items carry a `{}` marker when they hold `[[fields]]`.
- Saved splits into Bookmarks, Templates and Notes by what the content
  is rather than where it was filed. The groups start collapsed and
  remember their state between sessions.
- "Edit the contents of \<folder\>…" in the folder menu, listing its
  texts with a pencil on each.

### Changed
- 45 tests to 51.

## [4.0.0] - 2026-08-13

Rewritten in C# with WinUI 3. Same program, same data, same shortcut —
but the shortcut now answers every time, which is the reason the rewrite
happened at all.

### Changed
- **The global shortcut sits on a message-only window** that lives as
  long as the process, not as long as the panel. The Python version
  registered a thread hotkey and pumped it from a worker; a message with
  no window attached is never dispatched to a window procedure, so it
  answered a few times and then stopped. Measured at 100 presses out of
  100, and again at 30 out of 30 on the installed build.
- **The clipboard reports by event** instead of being polled every 0.7
  seconds. `WM_CLIPBOARDUPDATE` arrives more than once per copy, so a
  sequence-number filter separates a real copy from a repeat.
- **One process instead of two.** Working set went from 207 MB to
  120 MB installed; the panel opens in 16–25 ms.
- The theme follows Windows and switches while the panel is open. Mica
  shows through unless one of the twelve backgrounds is picked.
- Settings rows stack instead of splitting into two columns. Two columns
  need a 380-pixel panel to be 455 wide, and the dropdown truncated from
  the left without ellipsis — `Ctrl + Shift + V` read as
  `l + Shift + V`, which looks like a different shortcut rather than a
  cut one.
- The program installs to `%LOCALAPPDATA%\Programs\pastepad` and keeps
  its data in `%LOCALAPPDATA%\pastepad`. Uninstalling can no longer
  touch the history, by construction rather than by asking first.

### Added
- An installer: one 47 MB `.exe`, no administrator prompt, an entry in
  Add or remove programs, and its own uninstaller.
- Language picker for the four translations that already existed but
  had no way to be chosen.
- Accessible names on the icon buttons and the eighteen accent swatches,
  which had none.

### Fixed
- Accents and opening punctuation across all four languages. The Spanish
  read `Como se enseñan` and `Si, borrar`; French had none at all.
- Every accent colour now clears WCAG AA contrast, checked by
  calculation. The subtitle colour failed on all twelve backgrounds.
- Saved titles are stored whole. A one-line summary was being written to
  `snippets.json` with its ellipsis inside the data.
- A file that exists but cannot be read is marked and never overwritten.
  `File.Exists` returns false when permission is denied, so an
  unreadable history could pass for a first run and get replaced with an
  empty one.

### Removed
- The Python implementation. It lives in the `ultima-version-python`
  tag and in `v3.0.1`.
- The window size presets. The panel resizes by dragging and remembers
  where it was left.

## [2.0.0] - 2026-08-12

### Changed
- **Rewritten as a package.** One 2,300-line file with a 950-line class
  became eight modules with one job each: `modelo` owns the data and
  never imports tkinter, `windows` holds everything that talks to the
  OS, `busqueda` does the ranking, `tema` holds the colours and the
  reusable pieces, `lista` draws the rows, `dialogos` has the popups,
  and `panel` only coordinates them.
- Saving is atomic — writes go to a temporary file and get moved into
  place, so a crash mid-write can no longer leave a truncated JSON.
- Roomier layout: bigger rows, a real type scale, spacing on a 4px grid,
  and a palette with mid-tones instead of jumping from card to text.

### Added
- 15 tests covering folders, pinning, trimming, templates and search
  ranking. They run without opening a window, and the release workflow
  runs them before building.

## [1.2.0] - 2026-08-12

### Added
- The shortcut is configurable, and now defaults to Ctrl+Shift+V, which
  the left hand reaches without letting go of the mouse
- Its own icon, bundled into the executable and shown on dialogs
- Error log: an unhandled failure now writes to `errores.log` and says so,
  instead of the window vanishing with no trace
- Illustrations in the README, drawn as SVG so they follow GitHub's theme

### Fixed
- Rounded corners actually apply: the region was being set on Tk's inner
  widget rather than the window Windows knows about

### Changed
- The build embeds version metadata, so the file has a name and an author
  in Properties instead of showing up blank

## [1.1.0] - 2026-08-11

### Added
- Delete a folder and everything inside it, from a labelled button or
  the folder chip's right-click menu
- Rename folders — saved texts move with them
- Multi-select mode: tick several rows and delete them together
- Four panel sizes — mini, small, medium, large — from the appearance dialog.
  Free edge-dragging was tried and dropped: CustomTkinter does not
  repaint its widgets reliably when a window resizes dozens of times a
  second, which left stripes of the previous frame on screen and made
  the whole panel sluggish. Applying a size once does neither.
- Honours the Windows clipboard formats that password managers use to
  mark content as private — that content is never even read
- Pause button that stops capture without closing the app

### Changed
- The clipboard is only read when Windows' sequence number changes,
  instead of every 900 ms regardless
- Search index caches normalised text per entry; rebuilding it dropped
  from ~27 ms to ~0.02 ms
- The resize cursor only updates when the edge zone actually changes
- Hover and selection recolour two rows instead of redrawing the whole
  canvas — with a large window that alone was eating most of a core


## [1.0.0] - 2026-08-11

### Added
- Automatic clipboard history with pinning, text and images
- Saved texts organised into folders
- Ranked search across both tabs, accent-insensitive, words in any order
- Fill-in templates using `[[field]]` placeholders
- Rich text paste into Word and Outlook; plain text with Ctrl+Enter
- Bulk import: one note per line, or everything in a single note
- Six accent colours; follows the Windows light/dark theme
- Starts with Windows
