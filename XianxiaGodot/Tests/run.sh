#!/bin/bash
# 无头跑规则层测试（Core/Rules 不依赖引擎）：bash Tests/run.sh [big] [only=名字片段]
set -e
cd "$(dirname "$0")/.."
E=${DOTNET_SDK:-/usr/local/share/dotnet}
R=$(ls -d $E/packs/Microsoft.NETCore.App.Ref/*/ref/net8.0 | head -1)
C=$(ls $E/sdk/*/Roslyn/bincore/csc.dll | head -1)
V=$(ls $E/shared/Microsoft.NETCore.App | head -1)
O=${XXG_OUT:-/tmp/xxg_tests}; mkdir -p $O
$E/dotnet $C -nologo -optimize+ -target:exe -langversion:9.0 -nowarn:0169,0649,0414 -out:$O/t.dll \
  $(ls $R/*.dll | sed 's/^/-r:/') $(find Core -name '*.cs') Tests/*.cs
echo "{\"runtimeOptions\":{\"tfm\":\"net8.0\",\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"$V\"},\"configProperties\":{\"System.GC.Server\":true}}}" > $O/t.runtimeconfig.json
# 服务器 GC：多代搭架并行想事时分配多，工作站 GC 拖成串行
# 不带参数：非计时用例按类分片并行，计时用例最后串行
if [ $# -eq 0 ]; then
  N=${XXJ:-6}; rc=0
  for k in $(seq 0 $((N-1))); do $E/dotnet $O/t.dll shard=$k/$N > $O/shard$k.log 2>&1 & done
  wait || true
  for k in $(seq 0 $((N-1))); do grep -v "^全部通过\|失败$" $O/shard$k.log; grep -q "失败$" $O/shard$k.log && rc=1; done
  echo "-- 计时用例（串行）"
  $E/dotnet $O/t.dll timed || rc=1
  grep -h "^FAIL" $O/shard*.log | sed 's/^/并行段 /'
  exit $rc
fi
$E/dotnet $O/t.dll "$@"
