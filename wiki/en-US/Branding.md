# Branding

Português (Brasil): [Identidade visual](Identidade-Visual)

Reminders can carry your company name, colors, logo, banner and notification icon, together with your own message texts and support contacts. This page lists the branding settings, the rules images must meet, how remote images work (off by default), and how packaged assets are installed. Every image is validated by the service before a user session sees it, and any failure falls back to the built-in look.

## Text and color settings

| Setting | Registry value | Default | Limit |
|---|---|---|---|
| Company name | `CompanyName` | empty | 100 characters |
| Department name | `DepartmentName` | empty | 100 characters |
| Application display name | `ApplicationDisplayName` | `Reboot Manager` | 64 characters |
| Primary color | `PrimaryColor` | `#0F6CBD` | `#RRGGBB` |
| Secondary color | `SecondaryColor` | `#0A3D73` | `#RRGGBB` |
| Warning color | `WarningColor` | `#F7B500` | `#RRGGBB` |
| Critical color | `CriticalColor` | `#C42B1C` | `#RRGGBB` |
| Theme | `ThemeMode` | 0 (System) | 0 System, 1 Light, 2 Dark |
| Support URL | `SupportUrl` | empty | 512 characters |
| Support e-mail | `SupportEmail` | empty | 254 characters |
| Support phone | `SupportPhone` | empty | 40 characters |

* `CompanyName` and `DepartmentName` are shown in the header of the window. Both are plain text.
* `ApplicationDisplayName` also names the shortcut in the Start menu that carries the identity of the toasts (`Jornada365.RebootManager`). Windows shows this name as the sender. When the policy changes the name, the service replaces the shortcut at once.
* `SupportPhone` and `SupportEmail` are shown as text at the bottom of the window. The button **Get help** opens `SupportUrl` (only `https`), or a message to `SupportEmail` when there is no address of a page. `ShowSupportLink = 0` hides all of this.
* Colors are used as accents. In Windows high contrast mode the system colors always win. Text on accent colors is adjusted automatically for contrast ([Accessibility](Accessibility)).
* The stage colors are warning and critical accents; the final countdown uses the critical color.

## Images

| Setting | Registry value | Used in |
|---|---|---|
| Logo | `LogoPath` | Reminder window header and toast logo |
| Banner | `BannerPath` | Reminder window header image (not used in toasts) |
| Notification icon | `NotificationIconPath` | Notification area icon (`.ico` only) |
| SHA-256 pins | `LogoSha256`, `BannerSha256`, `IconSha256` | Optional integrity check (64 hex characters) |

Each path is up to 1024 characters and can be:

* a local absolute path (for example `C:\ProgramData\Jornada365\RebootManager\Assets\logo.png`);
* a UNC path;
* an `https` URL, only if remote branding is allowed (see below).

Validation applies to all of them:

| Rule | Detail |
|---|---|
| Format | PNG, JPEG or ICO. The extension must be `.png`, `.jpg`, `.jpeg` or `.ico`, and the content decides which format it is |
| Size | At most 2 MB and 4096 pixels per side |
| Hash | If a SHA-256 is configured, it must match |
| Path | No `..` segments, no device paths, no reparse points (symbolic links and junctions) |
| Cache | The service stores a checked copy in `C:\ProgramData\Jornada365\RebootManager\Cache`, and the reminders read only that copy. Users cannot write there |
| Failure | The image is skipped, event 2200 is logged (Warning) and the built-in image is used |

An ICO file is the only format used for the notification area icon; PNG and JPEG files are ignored there and the default icon is shown.

## Remote images

Remote branding is **off by default** (`AllowRemoteBranding = 0`). To use it:

1. Set `AllowRemoteBranding = 1`.
2. List the permitted host names in `AllowedBrandingHosts` (comma-separated, up to 512 characters).
3. Use `https` URLs only, without credentials in the URL.

Rules:

* At most 4 requests in a row (the address and its redirects), and each one is checked against the allowed hosts.
* The download times out after 15 seconds.
* UNC paths are read with the account of the computer, not with that of the user, and the name of the server must be in `AllowedBrandingHosts` too.
* Pin the image with the matching SHA-256 value when the host is not fully under your control.

When the network or the host is not available, the last checked copy of the same address stays in use and the service tries again later.

## Packaged assets

The simplest way needs no build: extract [Intune-RebootManager-2.0.0-Package.zip](https://github.com/sesantanajr/Intune-RebootManager/releases/download/v2.0.0/Intune-RebootManager-2.0.0-Package.zip), put your images (`png`, `jpg`, `jpeg`, `ico`, up to 2 MB each) into a folder `Assets` next to `Install.ps1` and create the `.intunewin` file from the folder with the Microsoft Win32 Content Prep Tool. `Install.ps1` copies them to `C:\ProgramData\Jornada365\RebootManager\Assets`, where users can read but not write. Then point `LogoPath` and the other settings at those files. If you build the package yourself, `-AssetsPath <folder>` does the same ([Building from source](Building-from-Source)).

## Message texts

Titles, stage messages, the footer and button texts come from the message policies and accept variables such as `{CompanyName}` and `{RemainingTime}`. See [Message variables](Message-Variables). Leave a text empty to use the built-in English or Portuguese text.

## Checklist

1. Prepare a PNG logo (square, transparent background works best on both themes) and keep it small.
2. Decide between packaged assets (simplest) and a UNC or https location.
3. Set the paths, optionally the SHA-256 pins, and validate with `RebootManager.Diagnostics.exe validate-policy` ([Diagnostics CLI](Diagnostics-CLI)).
4. Preview every stage in light and dark themes with `preview` ([Testing and simulation](Testing-and-Simulation)).
5. Check `J365-RebootManager-Service.log` for event 2200 after the policy arrives ([Logs](Logs)).
