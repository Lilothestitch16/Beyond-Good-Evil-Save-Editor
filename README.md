# BG&E 20th Anniversary Save Editor

A Windows save editor for **Beyond Good & Evil – 20th Anniversary Edition**. It's a single `.exe` with nothing to install. It opens your save slots, lets you change money, pearls, health, inventory, progress counters and any other value in the save, and writes the file back in the game's own format.

> Unofficial fan tool. Not affiliated with or endorsed by Ubisoft. Always keep backups of your saves.

---

## Requirements

- Windows 10 or 11, which already include the .NET Framework 4.8 this needs. It also runs on Windows 7 or 8 with .NET Framework 4.5 or later.
- Save files from the **20th Anniversary Edition**. Saves from the original game or the HD version use a different format and are rejected.

## Quick start

1. **Quit the game** (back to the desktop, not just the menu).
2. Run `BGE_SaveEditor.exe`. Windows SmartScreen may warn about an unsigned app; click **More info → Run anyway**.
3. The editor opens your save folder on its own:
   ```
   %USERPROFILE%\Saved Games\Beyond Good & Evil - 20th Anniversary Edition
   ```
   If it doesn't, use **File → Open save folder...**.
4. Click a slot on the left, change values, then press **Ctrl+S**.
5. Start the game and load the slot.

You can also drag a `.sav` file or a folder onto the exe, or pass one on the command line.

## Save files

| File | Contents |
|---|---|
| `slot0.sav` … `slot4.sav` | Game slots 1–5 (the editor shows them as Slot 1–5) |
| `global.sav` | Options, volume, controls and unlocked skins |
| `*.bak` | The game's own backup copy, identical to the matching `.sav` |

## Features

### Quick edit tab
The common values in one table. Click a value, type a number and press **Enter**.

| Group | Fields |
|---|---|
| Resources | Units (money), Pearls in inventory, Pearls collected (all time) |
| Jade / Pey'j / Double H | Health, Max health, Inventory capacity |
| Progress | Vehicle upgrades, MDisk ownership flags, Published reports, Mails, Door codes, Gadget count, Current day, Total play time |
| Stats | Soldiers defeated, Speeding fines, Hyllis attacks, Death count |
| Mini-games | Palet wins/games/training level, Racing champion rank, Bounty hunter rank |

Some values are kept in sync for you:
- **Pearls** also updates the pearl slot in Jade's inventory.
- **Total play time** also updates the time shown on the load screen.

Buttons at the top: **Give Flight Stabilizer...** and **Refill health**.

### Inventory tab
Item counts for every character row in the save (`objet_inventaire`). Jade, Pey'j and Double H come first. Rows that hold anything are highlighted.

Ubisoft never documented what most slot numbers are, so only **slot 45 = Pearls** is named. A value of `1` usually means "owns this item"; bigger numbers are stack counts.

### All fields tab
The whole save as a tree, so nothing is out of reach.
- Type part of a field name in the search box and press **Enter** (or **Find next**).
- Select a value, type the new one and press **Enter** or **Apply**.
- Values keep their original type: whole numbers stay whole numbers, decimals stay 32-bit floats.
- Arrays and maps can't be resized, which keeps the save structure valid.
- The photo album (`Photo_Buffer`) is shown but not editable.

### Tools menu

| Item | What it does |
|---|---|
| Refill health | Sets current health to max for Jade, Pey'j and Double H |
| Max out Units | Sets money to 999,999,999 |
| Own all MDisks | Sets every MDisk ownership bit (asks first, showing old and new values) |
| Give Flight Stabilizer... (Ctrl+G) | Gives any number of Flight Stabilizers (see below) |
| Set up Flight Stabilizer... | Redoes the stabilizer setup |

## Give Flight Stabilizer

Gives any amount from 0 up to **2,147,483,647**, the largest number the save format holds. Quick buttons: 1, 2, 99, 999 and Max.

### One-time setup
No public source documents which inventory slot holds the Flight Stabilizer, so the editor learns it from your own saves the first time:

1. Make a save **before** buying a Flight Stabilizer.
2. Buy one at the Mammago Garage and save to a **different** slot.
3. Click **Give Flight Stabilizer...** and pick the *before* and *after* files, then click **Compare**.
4. The editor lists every field that changed:
   - **Ticked:** the item slot, story flag bits and the upgrade counter.
   - **Unticked:** play time, pearls spent, position and other noise.

   Adjust the ticks if needed, then click **Save setup**.

If you already know the slot, choose **"I already know the inventory slot"** and enter the inventory row and slot number instead.

The setup is saved to `%APPDATA%\BGE_SaveEditor\flight_stabilizer.txt` and reused from then on. Use **Change setup...** in the Give dialog to redo it.

### What the button writes
| Kind of field | What happens |
|---|---|
| Inventory count | Set to the amount you choose |
| Flag bits | Only the bits that changed during the purchase are turned on or off |
| Other counters | Raised to at least the "after" value |

The option **"Raise that inventory's capacity so the amount isn't capped"** (on by default) lifts the matching `Perso_ID_inventaire_max` so the game doesn't clamp the count.

> Tip: try 1 or 2 first and check in game before going to Max. Normal play only has two stabilizers, and the game's reaction to huge counts is untested.

## Saving and backups

- Nothing is written until you save (**Ctrl+S** or **File → Save**). The title bar shows `*` when there are unsaved changes.
- Before overwriting, the editor copies the original into a **`SaveEditor backups`** folder next to your saves, with a timestamp (for example `slot0.sav.20261219-132700`). **File → Open backups folder** opens it.
- **Also update the matching .bak file** (File menu, on by default) writes the same data to `slotN.bak`, so both copies match like the game expects.
- The new file is checked before and after it's written. If anything fails, the original is left untouched.
- If the game is running, the editor warns you before saving.

### Restoring a backup
Copy a file from `SaveEditor backups` back into the save folder and remove the timestamp from its name (for example `slot0.sav.20261219-132700` → `slot0.sav`). Do the same for the `.bak` if you want both to match.

## Troubleshooting

| Problem | Fix |
|---|---|
| Edits don't show up in the game | Make sure the game was fully closed when you saved. If Ubisoft Connect cloud sync is on, it may restore the cloud copy; turn off cloud saves for this game, then save again. |
| "Header not recognized" / "Unknown save signature" | The file isn't a 20th Anniversary save, or it's damaged. Try the matching `.bak` or a backup. |
| Save folder not found automatically | Use **File → Open save folder...** and pick the folder that contains `slot0.sav`. |
| SmartScreen blocks the exe | Click **More info → Run anyway**. The exe isn't code-signed. |
| A slot shows "Can't read: Method not found..." | You're running an early build. Download the latest exe. |

## File format (for the curious)

Every `.sav` / `.bak` file is laid out as:

```
offset 0   8 bytes   magic           63 2C 3F ED 1B 46 DC 2E   (same in every file)
offset 8   9 bytes   data length     8 lowercase hex digits + '\n'
offset 17  9 bytes   version         8 hex digits + '\n'
offset 26  N bytes   CBOR data       (RFC 8949)
then       1 byte    '\n'
```

- There is **no checksum**. Only the length field has to match the data.
- The CBOR root is a map. Slots contain `Header_*` fields (map number, play time, date, death count), `PhotoHeader_*`, `Photo_Buffer` (about 4.6 MB of photo data) and `Ai_Buffer`, a map of about 80 game variables with mostly French names (`f_sally_fric` = money, `i_Nb_Perles` = pearls, `Perso_ID_Energie_max` = max health, `objet_inventaire` = inventories…).
- Character rows in `Perso_ID_*` and `objet_inventaire`: **8 = Jade, 9 = Pey'j, 10 = Double H**. Rows 0 and 1 appear to be the vehicles.
- Numbers use the smallest integer encoding; decimals are 32-bit floats. The editor keeps each value's original type, so an unedited file is rewritten byte for byte.

## Building from source

The source is in `BGE_SaveEditor_source.zip`: `Cbor.cs`, `MainForm.cs`, `Stabilizer.cs` and `app.ico`.

**With Mono (Linux/macOS):**
```sh
mcs -target:winexe -optimize+ -out:BGE_SaveEditor.exe -win32icon:app.ico \
    -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Core.dll \
    Cbor.cs MainForm.cs Stabilizer.cs
```

**With Visual Studio:** create a *Windows Forms App (.NET Framework)* project targeting 4.x, delete the template's form and `Program.cs`, and add the three `.cs` files.

**Self-test:** checks that files rebuild byte for byte and returns the number of failures as the exit code.
```sh
BGE_SaveEditor.exe --selftest slot0.sav slot1.sav global.sav
```

When changing the code, stick to APIs that exist in .NET Framework 4.x. Mono accepts some newer overloads (such as `string.Split(char)`) that crash on Windows.

## Disclaimer

Editing saves can break progress or cause unexpected behavior in the game. Keep backups and use at your own risk. *Beyond Good & Evil* is a trademark of Ubisoft Entertainment.
