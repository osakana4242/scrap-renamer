# ScrapRenamer

## Basic Information

* Software: ScrapRenamer
* Version: 1.1.1
* Type: Freeware
* Supported OS: Windows 11 (64-bit)
* Author: Osakana Sankawa
* Website: https://github.com/osakana4242/scrap-renamer
* Contact: osakana4242@gmail.com

## Overview

A text editor-style file renaming tool.

After dragging and dropping files, you can edit the list of file names just like in a text editor.
Click the Execute button (or press Ctrl+S) to rename the files in bulk.

The editor uses the [Monaco Editor](https://github.com/microsoft/monaco-editor), the same editor used by [VS Code](https://github.com/microsoft/vscode).

## Main Features

- Apply edited rename changes (Ctrl+S)
- Find and Replace (Ctrl+H)
- Multiple cursors
  - Add a cursor above (Ctrl+Alt+Up)
  - Add a cursor below (Ctrl+Alt+Down)
- Case conversion (Ctrl+Shift+P)
  - UPPERCASE
  - lowercase
  - camelCase
  - snake_case
  - PascalCase

## Usage

* Run `ScrapRenamer.exe`.
* If "Windows protected your PC" is displayed, select
"More info" → "Run anyway".

## Adding to the "Send to" Menu

* Press `Win+R` to open `Run`, enter `shell:sendto` in the name field, and select `OK`.
* When the `SendTo` folder opens, drag and drop `ScrapRenamer.exe` into it while holding `Ctrl+Shift` to create a shortcut.
* Rename `ScrapRenamer.exe - Shortcut` to `ScrapRenamer`.

## License

This software is licensed under the 0BSD License.
You may use, modify, and redistribute it freely without crediting the author.
See `LICENSE.txt` for details.

## Changelog

### v1.2.0

#### Added and Improved

* Added a progress indicator during the renaming process.
* Improved the wording of error messages and confirmation dialogs, and added English translations where they were missing.

#### Bug Fixes

* Fixed an issue where canceling the directory loading mode selection dialog prevented further operations.

### v1.1.1

* Fixed a bug where dropping files while the application was preparing to start prevented the editor screen from being displayed.
* Fixed a bug where switching from "File Name (without extension)" to another mode could modify filenames consisting only of an extension.
* Fixed a bug where the pointer remained hidden on a dialog displayed when there was a problem with the rename operation while "Hide pointer while typing" was enabled in Windows.
* Fixed a bug where selecting "Overwrite" or "Overwrite All" when duplicate file names were detected did not perform the rename operation.

### v1.1.0

* Added support for pasting multi-line text with a single cursor
* Improved multi-cursor paste to allow partial pasting when the number of selected lines differs from the number of lines in the clipboard
* Added the ability to change the language from Settings


### v1.0.0

* Initial release
