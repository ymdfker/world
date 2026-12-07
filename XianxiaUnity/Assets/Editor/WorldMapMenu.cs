// 遥控用：开关世界俯视图、切图层（播放中有效）
using UnityEditor;
namespace Xianxia.EditorTools
{
    static class WorldMapMenu
    {
        [MenuItem("Xianxia/世界俯视 开关")] static void Toggle() => Game.WorldMap.IsOpen = !Game.WorldMap.IsOpen;
    }
}
