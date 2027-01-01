# Space Game

A real-time space strategy game made with Godot 4.8 and C#. So far it holds
two things: a three-planet match with lanes, colonies, income, shipbuilding and
enemy raids, and a single fleet battle against a computer opponent.

## Open and run

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and the **.NET** version of [Godot 4.8](https://godotengine.org/download).
2. Open `project.godot` in Godot and press F5.

## Where things are

- `Sim/`: the rules. Plain C# that knows nothing about Godot. It moves in fixed steps of 1/20 second and changes only through commands, so it can later run on a server for online play.
  - `ShipStats.cs`: every number that balances the ships.
  - `Battle.cs`: the space around one planet: movement, weapons, lanes out, bombardment.
  - `Galaxy.cs`: the map: planets, lanes, income, shipyard, colonies and raids. Its numbers are in `Rules` at the top.
  - `EmpireComputer.cs`: plays the player's side of the map in tests.
  - `Loadout.cs`: the upgrades (guns, armor, shields) and their numbers.
  - `ComputerPlayer.cs`: the opponent. It sends the same commands as the player.
- `Game/`: camera, controls, drawing, sound and menus. It reads the battle and sends commands.
- `Tests/`: checks for the rules.

## Check

    dotnet run --project Tests -c Release
    dotnet build SpaceGame.csproj
    godot --headless --path . --fixed-fps 30 -- --selftest

The last plays the real game with made-up mouse and key presses. Leave out
`--headless` and add `--shots=folder` to save pictures. Add `--only=battle`, `map`
or `raid` for one part, and `--quick` on a computer without a graphics card.

## Make the Windows version

Install the export templates in Godot (Editor > Manage Export Templates), then:

    godot --headless --export-release Windows build/SpaceGame/SpaceGame.exe

The `.exe` needs the `data_SpaceGame_windows_x86_64` folder beside it.
