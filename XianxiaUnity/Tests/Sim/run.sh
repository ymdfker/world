#!/bin/bash
# 无头跑模拟层测试（Rules + Sim 不依赖 Unity）：./Tests/Sim/run.sh [pace]
set -e
cd "$(dirname "$0")/../.."
E=/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/Resources/Scripting/DotNetSdk
R=$(ls -d $E/packs/Microsoft.NETCore.App.Ref/*/ref/net8.0 | head -1)
C=$(ls $E/sdk/*/Roslyn/bincore/csc.dll | head -1)
V=$(ls $E/shared/Microsoft.NETCore.App | head -1)
O=/tmp/xx_simtests_$(pwd | md5 | cut -c1-8); mkdir -p $O
$E/dotnet $C -nologo -target:exe -langversion:9.0 -nowarn:0169,0649,0414 -out:$O/t.dll \
  $(ls $R/*.dll | sed 's/^/-r:/') Assets/Scripts/Rules/*.cs Assets/Scripts/Sim/*.cs Tests/Sim/*.cs
echo "{\"runtimeOptions\":{\"tfm\":\"net8.0\",\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"$V\"}}}" > $O/t.runtimeconfig.json
$E/dotnet $O/t.dll "$@"
