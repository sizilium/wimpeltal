<p align="center"><a href="https://sizilium.github.io/wimpeltal/"><img src="docs/img/village.webp" width="860" alt="A Wimpeltal village with castle, arena and roads full of carriers"></a></p>

# Wimpeltal · back to the roots

**Build a medieval valley, one road at a time.** An open source settlement game for the browser: tutorial, 31 missions, free play and online games for up to four players. On computers, tablets and phones, in 13 languages, without ads or trackers.

**[Take a look](https://sizilium.github.io/wimpeltal/)** · **[Report a bug or share an idea](https://github.com/sizilium/wimpeltal/issues/new/choose)** (any language)

## Build and play

On Windows with [PowerShell 7](https://github.com/PowerShell/PowerShell), the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) and Python 3.11 or newer:

```powershell
git clone https://github.com/sizilium/wimpeltal.git
cd wimpeltal
./Publish-Web.ps1 -Output play -NoZip
py serve_web.py --directory play
```

Open <http://127.0.0.1:8080/> and play.

More (in German): [release build and web hosting](WEB.md) · [server for online games](Hosting/README.md) · [Windows version](WINDOWS.md)

## Open source

Licensed under the [GPL-3.0](LICENSE) or later. Use it, change it, share it.

Wimpeltal started from [freeserf.net](https://github.com/Pyrdacor/freeserf.net) by Robert Schneckenhaus, which is based on [freeserf](https://github.com/freeserf/freeserf) by Jon Lund Steffensen. Almost everything has been made anew since. Graphics and music were created with AI tools.
