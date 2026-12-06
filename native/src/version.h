// The EnderLink for Terraria version. Players can only play together on the same version.
#pragma once

// Players can only play together on the same EnderLink version: the tunnel protocol and features change between
// releases. Bump this with every release (it is shown in the panel and must match the GitHub release tag).
// The game side (EnderLink.Terraria.exe) checks that the bridge it extracted reports the same version.
inline const char *kVersion = "0.2.0";
