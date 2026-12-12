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

* `ApplicationDisplayName` also names the Start menu shortcut that carries the toast identity (`Jornada365.RebootManager`). The service creates the shortcut in the common Programs folder when it starts and, when the name has changed, removes the previous one and creates the new one (so a new name takes effect after a service restart); its path is stored in the product key as `ShortcutPath`. Windows shows this name as the toast sender.
* The support link opens only `https` URLs and `mailto:` addresses. When no valid https URL is set, a valid `SupportEmail` is used as a `mailto:` link.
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
| Format | PNG, JPEG or ICO, recognized by the file header, not by the extension |
| Size | At most 2 MB and 4096 pixels per side |
| Hash | If a SHA-256 is configured, it must match |
| Path | No `..` segments, no device paths, no reparse points (symbolic links and junctions) |
| Cache | A validated copy is stored in `C:\ProgramData\Jornada365\RebootManager\Cache` as `<asset>-<first 16 hex of the hash>.<extension>`, and user sessions read only that cache |
| Failure | The image is skipped, event 2200 is logged (Warning) and the built-in image is used |

An ICO file is the only format used for the notification area icon; PNG and JPEG files are ignored there and the default icon is shown.

## Remote images

Remote branding is **off by default** (`AllowRemoteBranding = 0`). To use it:

1. Set `AllowRemoteBranding = 1`.
2. List the permitted host names in `AllowedBrandingHosts` (comma-separated, up to 512 characters).
3. Use `https` URLs only, without credentials in the URL.

Rules:

* Redirects are followed up to 4 hops, and each hop is checked against the allowed hosts.
* The download times out after 15 seconds.
* UNC paths are read with the computer account (SYSTEM), not the user's.
* Pin the image with the matching SHA-256 value when the host is not fully under your control.

The cache means the device keeps showing the last validated image when the network or host is unavailable.

## Packaged assets

The Intune package builder accepts `-AssetsPath <folder>`. Files in that folder with the extensions `png`, `jpg`, `jpeg` and `ico`, up to 2 MB each, are placed in the package `Assets` folder, and `Install.ps1` copies them to `C:\ProgramData\Jornada365\RebootManager\Assets`. Standard users can read that folder. Then point `LogoPath` and the other settings at those files. See [Building from source](Building-from-Source).

## Message texts

Titles, stage messages, the footer and button texts come from the message policies and accept variables such as `{CompanyName}` and `{RemainingTime}`. See [Message variables](Message-Variables). Leave a text empty to use the built-in English or Portuguese text.

## Checklist

1. Prepare a PNG logo (square, transparent background works best on both themes) and keep it small.
2. Decide between packaged assets (simplest) and a UNC or https location.
3. Set the paths, optionally the SHA-256 pins, and validate with `RebootManager.Diagnostics.exe validate-policy` ([Diagnostics CLI](Diagnostics-CLI)).
4. Preview every stage in light and dark themes with `preview` ([Testing and simulation](Testing-and-Simulation)).
5. Check `J365-RebootManager-Service.log` for event 2200 after the policy arrives ([Logs](Logs)).
