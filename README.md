# AlwaysDeagleSpecialDraw

BepInEx + Harmony client plugin for SPT/EFT 0.16.9.0.40087.

Current version: `0.5.0`.

Purpose: force the first-person Desert Eagle draw animator inputs to the known special-draw values every time the local player switches to a Desert Eagle.

This first test build intentionally changes only animator parameters:

- `WeaponLevel = 3`
- `AmmoInChamber = 1`
- `AmmoInMag = 1`

It does not modify the weapon item, chamber contents, magazine count, inventory state, server state, or Fika synchronization state.

V2 behavior: if the real Desert Eagle chamber is empty and the installed magazine has ammo, the plugin does not force the special draw. This lets the original first-draw chambering animation play.

V3 behavior: the patch is scoped to `GClass2055.Start(Action)` only and runs both before and after the draw operation. When the chambering case is detected, it actively writes non-special animator inputs (`WeaponLevel = 0`, real chamber count, real/best magazine count) so stale special-draw parameters from earlier frames do not leak into the draw transition.

V4 behavior: the Prefix decision is passed to the Postfix with Harmony `__state`. If Prefix sees an empty chamber with ammo in the installed magazine, Postfix keeps that same chambering-draw decision even if `GClass2055.Start` has already moved a round into the chamber by the time Postfix runs.

V5 behavior: after a preserved empty-chamber draw, `WeaponLevel` is restored to `3` after a short configurable delay so later reload animations can still use high-mastery/fast variants. V5 also restores `WeaponLevel=3` before local Desert Eagle reload decision/start methods.

## Target

Install only on the player client, for example:

`C:\Game\EFT 4\BepInEx\plugins\AlwaysDeagleSpecialDraw.dll`

Do not install this on the Fika Headless host unless you intentionally want to test client-side rendering code there.

## Build

From this folder:

```powershell
.\build.ps1
```

The output DLL is written to:

`dist\AlwaysDeagleSpecialDraw.dll`

## Install To MSI Client

The helper installer defaults to the player client path and refuses to install into the current root:

```powershell
.\install-client.ps1
```

Equivalent manual install:

```powershell
Copy-Item .\dist\AlwaysDeagleSpecialDraw.dll "C:\Game\EFT 4\BepInEx\plugins\AlwaysDeagleSpecialDraw.dll" -Force
```

## Supported Desert Eagle Template IDs

- `668fe5a998b5ad715703ddd6` - Desert Eagle Mk XIX .50 AE
- `669fa39b48fc9f8db6035a0c` - Desert Eagle L6 .50 AE
- `669fa3d876116c89840b1217` - Desert Eagle L6 .50 AE WTS
- `669fa3f88abd2662d80eee77` - Desert Eagle L5 .50 AE
- `669fa409933e898cce0c2166` - Desert Eagle L5 .357

## Config

After first launch, BepInEx creates:

`BepInEx\config\com.local.alwaysdeaglespecialdraw.cfg`

Options:

- `Enabled`: enable or disable the patch.
- `PreserveEmptyChamberMagazineDraw`: keep the vanilla chambering draw when the real chamber is empty and the installed magazine has ammo.
- `RestoreWeaponLevelAfterChamberingDelay`: seconds to keep `WeaponLevel` suppressed after an empty-chamber draw before restoring it for later reload animations.
- `DebugLogging`: log when a Desert Eagle animator override is applied.

## Preserved Versions

The first test version is preserved at:

`releases\v1\AlwaysDeagleSpecialDraw.dll`

The second test version is preserved at:

`releases\v2\AlwaysDeagleSpecialDraw.dll`

The third test version is preserved at:

`releases\v3\AlwaysDeagleSpecialDraw.dll`

The fourth test version is preserved at:

`releases\v4\AlwaysDeagleSpecialDraw.dll`
