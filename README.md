# CineMassacre

Client-side mod for SPT 5.0.0 and EFT 1.3.5.1.48982. After an NPC kill
attributed to the local player by a bullet, grenade fragment, explosion, or
thermobaric explosion, it triggers a configurable slow-motion sequence and
optionally focuses on the NPC. Explosion damage from other sources can also
trigger it when attributed to the local player. It does not modify or
recalculate damage. Explosion kills focus near the NPC rather than on a
specific impact point.

## Installation

With the game closed, place `CineMassacre.dll` in
`BepInEx\plugins\CineMassacre\` inside the SPT installation. The configuration is
generated at `BepInEx\config\com.ameisin.cinemassacre.cfg`.

## Configuration

Edit the configuration with the game closed or with a compatible settings
manager. F9 cancels the sequence; the key is configurable.

| Section / setting | Purpose |
|---|---|
| Camera / Enable cinematic camera | Enabled by default. Disable it to keep the normal camera during slow motion. |
| Camera / Position | `Impact` (default, near the impact on the player's side), `RightShoulder`, `BehindTarget` or `LeftShoulderFar` (farther back). |
| Camera / Distance | Distance from the impact, for `Impact` and `BehindTarget`. |
| Camera / Minimum target distance metres | Default 0. Targets at this distance or farther use the camera; closer ones only get slow motion. |
| Bullet camera / Follow bullet | Experimental, disabled by default. Replays the bullet path before showing the selected position. |
| Bullet camera / Impact seconds | Default 2. Time the bullet camera stays on the target after the impact; added to the sequence duration. |
| General / Slow motion scale | Time scale during the sequence. |
| General / Duration seconds | Real-time duration at full slow motion, excluding transitions. |
| General / Cooldown seconds | Minimum time between sequences. |
| Transitions / Slow motion entry seconds | Real-time duration of the entry transition; 0 is immediate. |
| Transitions / Slow motion exit seconds | Real-time duration of the exit transition; 0 is immediate. |
| Audio / Slow audio | Modifies the pitch and speed of active Unity sources; some external sources may ignore it. |
| Safety / Block near enemies | Disabled by default; blocks the sequence when potentially hostile NPCs are nearby. |
| Safety / Enemy radius metres | 3D radius around the player, with no consideration for walls. Excludes the victim and identified allies; unknowns count as threats. |

With the camera disabled, audio is still slowed if `Slow audio` is enabled. The
proximity filter, timings, and F9 work in both modes. Camera changes take
effect starting with the next sequence.

The camera moves closer to its subject when a wall or object is in the way. The
shoulder positions do not guarantee a clear line of sight, for example after a
grenade kill behind cover.

The bullet replay only applies to bullet kills with a path of at least 3 m. The
kill is reported after the impact, so the world is nearly frozen while a
placeholder projectile repeats the path. The camera starts on the right side of
the projectile and gradually swings behind it as it approaches the target.
The replay runs from the shot to the impact at 60 m/s (at least 0.4 s), and its
duration is added to the sequence duration. After the impact, the camera pulls
back and follows the body part that was hit before switching to the selected
position.

The shoulder positions switch the player to third person so that the whole body
is rendered, and restore first person when the sequence ends. If the shot history is unavailable, a
straight line is used.

The camera positions, distance threshold and bullet replay added in 0.5.0 have
not yet been verified in a raid.

## Development

.NET 10 SDK or higher is required. Build references are restored from the
feeds listed in `nuget.config`; game files are not included.

```powershell
dotnet build .\CineMassacre.csproj -c Release
dotnet run --project .\tests\TransitionTests\TransitionTests.csproj -c Release
```

The DLL is generated at `bin\Release\net10.0\CineMassacre.dll`. Do not
distribute game dependencies. Test changes in a separate SPT development
installation and keep a copy of the profile.

The included tests cover the transition curve and the replay path geometry, not the IL2CPP patches or
in-game behavior. Test bullet, grenade blast, and grenade fragment kills,
including kills by other actors, in both camera modes. Also test cancellation,
audio, proximity filtering, and restoration of time and physics. Mods that
control the camera, audio, pausing, or physics may interfere.

The log is at `BepInEx\LogOutput.log`; search for `CineMassacre` or
`Lethal impact sequence started`.
