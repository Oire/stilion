# Notifications

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of
these files.

A notification is what the user may act on later rather than at once. The app has one `NotificationCenter`
(`src/Stilion/Notifications`), and every window lists its notifications on the Notifications page of the panel
(`NotificationsPane`, View, Notifications, Ctrl+K N). They aren't kept in the session.

## Which way to tell the user

- **A dialog** for a question that needs an answer now: save changes, delete a file, a file changed on disk while
  it's edited here.
- **A notification** for what can wait, above all when there is something to do about it: an update, a tool or a
  language server that is missing, a connection lost, a file auto save couldn't save.
- **An announcement alone** (`IAnnouncer`) for the result of what the user just did, or why it can't be done. They
  are there to hear it, and it has nothing to come back to.
- **The log alone** for what went wrong in the background and needs nothing from the user, such as a daily update check
  that failed.

## Posting one

- `Message` is one short sentence, translated. Its `NotificationAction`s are buttons, each with a mnemonic: a letter
  that isn't Dismiss's, Clear All's or another action's, nor one of the menu bar's, in any language. Add it to
  `WindowCatalog`, so `MnemonicTests` sees it.
- The first action is what Enter does in the list. An action dismisses its notification just before it runs, unless it
  only opens something the user may cancel (`dismisses: false`, as Install does).
- **`Key`** says what it's about ("update", "connection:ubuntu"): one posted with the key of an earlier one, for the
  same window, takes its place. Whatever is tried again has a key, so retries never pile up.
- **`Window`** is the window it concerns, which alone lists it, and it goes when that window closes. Leave it null for
  what concerns every window.
- When what it says is no longer so, whoever posted it dismisses it: auto save's failure goes once the file is saved.
- What the user asked for may fail again while its notification is there. It isn't posted a second time, but the sentence
  is said again, so the command never ends in silence (`RipgrepController.TellMissing`).

## Told once

`NotificationCenter.Post` tells the user, once. Never announce the same thing beside it.

- While one of Stilion's windows is the foreground window, dialogs included, the sentence is announced in the window
  active last.
- While another program is in use, a Windows notification (a toast) says it instead, since screen readers read those
  by themselves. It's announced after all when the user turned that off (`notifications.toasts`) or Windows can't show
  it.
- It isn't announced when the list has the focus and selects it, as the first one or in place of the one selected:
  the screen reader reads it there.
- The status bar's count changes silently. Posting never shows the page, nor moves the focus or the selection.

## Windows notifications

- They need the installer's Start menu shortcut, which tells Windows whose they are. So `ToastPresenter` is made only when
  it's there (`ToastShortcut.Find`), and never for a check run, a test or a copy run with `--instance`: those announce.
- wxWidgets never gets the installer's shortcut: it can't read the AppUserModelID as Inno Setup writes it, and would
  show no toast (wxWidgets/wxWidgets#27619). It only checks the file it's given, so `ToastPresenter.Create` has it
  make one in the local folder and deletes that at once. Once a pinned WxKit carries the fix, `ToastTests` says so, and
  it gets the installer's again.
- `App.ToastShortcutPath` and `App.AppUserModelId` match `installer/stilion.iss`, which `InstallerScriptTests` check.
- Activating one brings its window to the front, on the page, with it selected. A modal dialog open there keeps the
  focus.
- Tests use a `FakeToastPresenter`, and `IsAppActive` says whether Stilion is in use (`testing.md`).
- Windows shows Stilion's icon beside its name, from that shortcut; a severity shows no picture of its own, since
  wxWidgets leaves it out of a toast.

## The panel's pages

The panel (`BottomPane`, View, Panel, Ctrl+J) is a notebook under the editor. Each page has an owner, which gives
`BottomPane.Add` a `BottomPanePage` before the session is restored: the name the session keeps, the tab's label, the
window, what gives its first control the focus (F6 lands there), and what makes its controls.

- **A page's controls are made as it first shows** (`Build`), so a window starts as fast with it as without.
- To show a page: `BottomPane.Select(name)`, then `PanelSplitter.ShowPane()`, then the focus, and only because the user
  asked for it.
- What fills a page in the background never moves its selection or the focus.
- Its letters share Alt with the menu bar: `WindowCatalog` has the panel shown.
- The panel's keys are the window's (`PaneNavigator`, `ChordHandler`): F6, Escape, Ctrl+K Up and Down. A page's own
  keys go through `MainWindow.HandleKey`, which its `CharHook` gives every key, as `NotificationsPane.HandleKey` does.
- **Escape in a page's field goes back to the editor**, as from its other controls; only a tree's own rename field keeps it.
- **Edit's commands work on the field with the focus** (`MainWindow.FocusedField`): wxWidgets leaves most of their
  shortcuts to a field, but not Ctrl+Z when it has nothing to undo, nor Ctrl+Y, which would then change the editor's text.
- A page that may be empty says so as the user comes to it (`NotificationsPane.FocusPage`): a screen reader reads an
  empty list as its name alone.

## The search page

`SearchPane` has the fields and the tree of results, `SearchController` runs the search and says how it ended, once.

- **Filling the tree is silent**, wherever the focus is: items are only added at the end, in the order ripgrep found them,
  and stay where they are. `SearchResultsSilenceTests` listen on MSAA and UI Automation.
- **Take the selection off before deleting items of a tree** (`TreeCtrl.Unselect`). As the selected item goes, wxWidgets
  selects its neighbors one after the other, which a screen reader reads, and gives the tree the focus, wherever that was.
- A new name of the item the user is on is read at once, so a file's new count waits until they leave it.
- **The first match comes at once**, often alone, and the others in batches (`SearchBatcher`), so a file's count may grow.
- **Many results come and go in parts**, so the window takes keys in between: each batch is shown before the next is
  asked for, and at most 500 files leave the tree at a time. Windows needs longer for each root of a tree the more there
  are: 20,000 files with one result each take over two seconds to go, 4,000 a fifth of a second.
- Another search, another folder, hiding the panel and closing the window stop the search under way.
- **Opening a match** (Enter in the tree, F4 and Shift+F4 from anywhere) goes through `MainWindow.OpenFileAsync`, as every
  file does, and `SearchController.FindRange` takes the match to the nearest place the text has now. The screen reader
  reads the editor as the focus comes to it, or to another tab. In the editor that has the focus already only the selection
  changes, so the match's line is announced, by Find Next's own code and words (`FindReplaceController.AnnounceMatch`),
  after "Wrapped to the first result." in the same announcement. `IsMatchAnnouncedFromEditor` turns both off.
- **Never select an item of a tree that hasn't the focus** when that must be silent: Windows' tree raises
  `EVENT_OBJECT_FOCUS` for the item it selects, wherever the focus is, even in an invisible or frozen tree. `SearchPane.Select`
  highlights the match (`SetItemDropHighlight`, which raises nothing) and selects it as the tree takes the focus.
- A file still being read when the user goes on to another match, search or tab doesn't open over it (`isWanted` of
  `DocumentService.OpenAsync`).
- The page says when a file in the results is open with unsaved changes (`SearchController.ShowNote`), since the search
  read it on disk; it's said with how the search ended, when it's so already then.
