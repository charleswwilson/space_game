# Space Game

A real-time space strategy game made with Godot 4.8 and C#. So far it holds one
fleet battle around one planet, against a computer opponent.

## Open and run

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and the **.NET** version of [Godot 4.8](https://godotengine.org/download).
2. Open `project.godot` in Godot and press F5.

## Where things are

- `Sim/`: the rules. Plain C# that knows nothing about Godot. It moves in fixed steps of 1/20 second and changes only through commands, so it can later run on a server for online play.
  - `ShipStats.cs`: every number that balances the ships.
  - `Loadout.cs`: the upgrades (guns, armor, shields) and their numbers.
  - `ComputerPlayer.cs`: the opponent. It sends the same commands as the player.
- `Game/`: camera, controls, drawing, sound and menus. It reads the battle and sends commands.
- `Tests/`: checks for the rules.

## Check

    dotnet run --project Tests -c Release
    godot --path . -- --selftest

The second plays the real game with made-up mouse and key presses.

## Make the Windows version

Install the export templates in Godot (Editor > Manage Export Templates), then:

    godot --headless --export-release Windows build/SpaceGame/SpaceGame.exe

The `.exe` needs the `data_SpaceGame_windows_x86_64` folder beside it.
