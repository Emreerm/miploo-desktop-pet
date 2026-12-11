<p align="center">
  <img src="assets/readme-banner.png" alt="Miploo for Mac and Windows: pixel desktop pets. Little pixels. Real company. Beside the text, the app icon: a pixel art ginger kitten resting its paws on a purple bar." width="800">
</p>

<h1 align="center">Miploo</h1>

<p align="center">
  <b>Pixel desktop pets for Mac and Windows. Little pixels. Real company.</b><br>
  Your own pet, in pixel art, walking along the bottom of your screen.
</p>

<p align="center">
  <a href="https://miploo.erim.digital">Website</a> ·
  <a href="#get-miploo">Get Miploo</a> ·
  <a href="#how-it-works">How it works</a> ·
  <a href="#what-your-pet-does">What your pet does</a> ·
  <a href="docs/guide.md">Guide</a> ·
  <a href="#privacy">Privacy</a>
</p>

<p align="center">
  <img src="assets/walk.gif" alt="A pixel art cream tabby cat walking to the right, made from a ChatGPT sprite sheet" width="257">
</p>

Miploo turns a photo of your pet into a pixel art companion that lives on your desktop. It strolls, sits, stretches, naps and sprints; it stops to be petted when your mouse rests on it, falls back down when you lift and drop it, and says a short line now and then in a pixel speech bubble. It is free, needs no account and makes no network requests.

<table>
  <tr>
    <td width="50%"><img src="docs/app-store/screenshots/en/1-hero.png" alt="Miploo on a Mac: a pixel art poodle on the desktop with a speech bubble saying it has landed, and the paw icon in the menu bar"></td>
    <td width="50%"><img src="docs/microsoft-store/screenshots/en/1-hero.png" alt="Miploo on Windows: the same pixel art poodle standing on top of the taskbar with a speech bubble, and the paw icon next to the clock"></td>
  </tr>
  <tr>
    <td align="center"><b>Mac</b>: a menu bar app</td>
    <td align="center"><b>Windows</b>: lives next to the clock</td>
  </tr>
</table>

## Get Miploo

| | Requires | How to get it |
| --- | --- | --- |
| **Mac** | macOS 14 or later | [Build it from source](docs/development.md#building-the-mac-app); two commands. A Mac App Store edition is built from the same code. |
| **Windows** | Windows 10 version 2004 or later, or Windows 11 (x64 and Arm64) | Free on the [Microsoft Store](https://apps.microsoft.com/detail/9NZXJTB2C0S0), or [build it from source](windows/README.md). |

The website, [miploo.erim.digital](https://miploo.erim.digital), has a live demo and the store links. There is no downloadable release on GitHub yet.

## How it works

1. **Copy the prompt.** Open the paw icon (in the menu bar on a Mac, next to the clock on Windows) and choose *Copy Prompt > All Actions (One Image)*.
2. **Generate one image in ChatGPT.** Start a new ChatGPT chat, attach a photo of your pet and paste the prompt. ChatGPT draws a pixel art sprite sheet on a magenta background: eight rows, one per action, six frames each. Download it at full size.
3. **Import it.** Choose *Import Sprite Sheet…* and drop the image on the window. Miploo finds the eight rows, removes the background, cuts every row into frames and lets you check them before saving.

<p align="center">
  <img src="assets/import-window.png" alt="The Import Sprite Sheet window: two pets, Rex and Mia, at the top; an eight-row sheet of a curly brown dog loaded; the six walk frames; and a review of all eight actions" width="520">
</p>

One image covers every action, so a single ChatGPT generation is enough (the free plan has a daily image limit). If one action comes out damaged, you can redo just that action with its own prompt in the same chat; see [Fixing one action](docs/guide.md#fixing-one-action).

The first time Miploo opens, a sample pet called **Boncuk**, a curly poodle, lands on your screen and gives a short tour, so you can try everything before making your own pet.

## What your pet does

- **Plays routines.** A stroll, a look around, a rest, a nap, a sprint. Only the Walk action is required; the pet uses each of the other seven (Run, Idle, Sit, Stretch, Sleep, Fall, Petted) once you import it.
- **Answers your touch.** Rest the mouse on it and it stops to be petted. Drag it up and let go, and it falls back down.
- **Follows the clock.** It naps more at night, says good morning only in the morning, and falls asleep when you step away from the computer, then welcomes you back.
- **Talks a little.** Short lines in a pixel speech bubble, in English or Turkish. Bubbles stay rare and can be turned off.
- **Has friends.** Keep up to five pets; they walk at the same time and greet each other by name when they meet.
- **Stays out of the way.** No window, no Dock icon or taskbar button. Small, medium or large pets. On Windows the pets step aside while a full-screen video, game or presentation is in front.

Every rule behind these (timings, the menu, importing, several pets) is in the **[guide](docs/guide.md)**.

## Mac and Windows

Both editions do the same things; the Windows one is a port of the Mac app's core, with its own tests.

| | Mac | Windows |
| --- | --- | --- |
| Where the paw lives | Menu bar | Notification area, next to the clock |
| Where pets walk | Bottom of the screen | On top of the taskbar |
| Start automatically | *Launch at Login* | *Start with Windows* |
| A deleted pet goes to | Trash | Recycle Bin |
| Command-line tool | [`screenpet-cli`](docs/command-line.md) (not in the App Store edition) | none |
| Built with | Swift, AppKit | C#, .NET, Avalonia |
| Languages | English, Turkish | English, Turkish |

Pets are stored per edition, so a pet made on one is imported again on the other from the same sprite sheet.

## Privacy

Miploo makes no network requests, needs no account or API key and collects no data. Your photo only goes where you send it yourself, in your own ChatGPT chat; the app only ever sees the finished sprite sheet you import. Pets and settings stay on your computer. To let pets sleep while you are away, Miploo reads the system's "time since the last input"; it asks for no permission and does not see what you type or where you click.

Full policies: [Mac](docs/app-store/privacy.md) · [Windows](docs/microsoft-store/privacy.md).

ChatGPT is a separate product of OpenAI, used with your own account and under its own terms. Miploo is not affiliated with, endorsed by or sponsored by OpenAI.

## Documentation

| | |
| --- | --- |
| [Guide](docs/guide.md) | First launch, the paw menu, actions, behavior, speech bubbles, several pets, importing |
| [Command line](docs/command-line.md) | `screenpet-cli` on the Mac |
| [Building and releasing](docs/development.md) | Building the Mac app, the Mac App Store edition, releases |
| [Windows edition](windows/README.md) | Building, running and testing the Windows app; [packaging](windows/packaging/README.md) |
| Store listings | [Mac App Store](docs/app-store/) · [Microsoft Store](docs/microsoft-store/) |

Found a problem or have an idea? [Open an issue](https://github.com/Emreerm/miploo-desktop-pet/issues).

## License

Miploo is released under the [MIT License](LICENSE).

### Credits

The sample pet Boncuk is the project owner's own image.

The speech bubble text uses [Pixelify Sans](https://github.com/eifetx/Pixelify-Sans), Copyright 2021 The Pixelify Sans Project Authors, licensed under the SIL Open Font License 1.1 (see `Sources/ScreenPet/Resources/OFL.txt`). The font is bundled with the app and loaded for Miploo only; it is not installed on your computer.
