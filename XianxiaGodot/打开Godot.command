#!/bin/bash
# 双击打开 Godot 编辑器（借用 Unity 自带的 .NET 8 SDK；以后装了官方 .NET SDK 就不需要这个脚本）
SDK=/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/Resources/Scripting/DotNetSdk
export DOTNET_ROOT=$SDK PATH=$SDK:$PATH
cd "$(dirname "$0")"
exec /Applications/Godot_mono.app/Contents/MacOS/Godot --editor --path . >/dev/null 2>&1 &
