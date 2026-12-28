# Windows application

The installer needs 64-bit Windows 10 or 11 and the driver of your printer. It
installs for the current user, without administrator rights, and includes
Node.js, SumatraPDF and PDFium. It is not code-signed yet, so Windows may show
a warning before running it.

The installer and the application are in English and Spanish. They follow the
language of Windows. To change the application, click **Español** or **English**
at the bottom of the window.

1. Install it, choose your printer and click **Save**.
2. Click **Print test label**. The ruler must measure 80 mm on paper.
3. Type the address of your web app under **Address**, for example
   `https://app.example.org`, and click **Save**.
4. Click **Show code** and type the code in your web app. If the app remembers the
   browser, you do this once per computer and browser.

| Control | Spanish | What it does |
| --- | --- | --- |
| Preview | Vista previa | Shows the selected job, the newest one or the test label |
| Paper in Windows | Papel en Windows | Paper size set in the driver. Turns yellow if the label has another size |
| Turn 90° | Girar 90° | Use it if labels come out sideways, then save |
| Remembered browsers: Forget | Navegadores recordados: Olvidar | Makes every remembered browser ask for a code again |
| Pause printing | Pausar impresión | Keeps receiving jobs without printing them |
| Cancel job | Cancelar trabajo | Cancels the selected job if it is still waiting |
| Clear queue | Vaciar cola | Cancels everything waiting and removes this program's documents from the Windows queue. Other documents stay |
| Start with Windows | Iniciar con Windows | Starts next to the clock when you sign in |
| View log | Ver registro | Opens the log, which is always in English |

The dot on the icon next to the clock is green when ready, yellow when paused or
not configured, and red after an error. Closing the window leaves the bridge
running. Quit from the menu of that icon.

The paper size comes from the driver. Label printers do not report the width of
the loaded roll, so change the size in the printer preferences and calibrate the
printer when you load a different one.

Settings, queue, log and saved PDFs live in `%LOCALAPPDATA%\XML Print Bridge` and
remain after uninstalling.

## Build the installer

On Linux, with a .NET SDK 8 or newer, Wine, ImageMagick, librsvg, unzip and Node:

```sh
windows/build.sh
```

Downloads are pinned by SHA-256 in `windows/checksums.sh`. The result is in
`windows/build/`. Set `XML_PRINT_TEST_LABEL` to a PDF outside this repository to
ship your own test label. Do not publish an installer that contains private data.
