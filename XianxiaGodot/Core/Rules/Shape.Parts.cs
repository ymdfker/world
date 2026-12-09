// 构件（阶段 1b-2a）：墙、门、顶、柱、篱笆、地板，一格一样。构件是料做的：会损耗、能拆（收回八成，两成落在原地）、能打坏（整个变成一堆料）。
//   支撑：墙、柱撑顶；顶从最近的支撑算起能伸多远看顶的材料，撑不住就塌成那格地上的一堆料。
using System;
using System.Collections.Generic;

namespace Xianxia.Rules
{
    public sealed partial class Shape
    {
        // ---------- 物理参数（起调） ----------
        public static float VolumeOf(PartKind k) => k switch
        {
            PartKind.Wall => 2.5f, PartKind.Pillar => 0.5f, PartKind.Door => 0.2f, PartKind.Roof => 0.3f, PartKind.Fence => 0.3f, PartKind.Floor => 0.1f, _ => 0,
        };
        public static int Span(Mat m) => m switch { Mat.Wood => 4, Mat.Thatch => 1, Mat.Stone => 1, Mat.Igneous => 1, _ => 0 };   // 顶能伸出几格；0 = 做不了顶
        public static float Strength(PartKind k, Mat m)
        {
            float s = m switch { Mat.Soil => 20, Mat.Gravel => 15, Mat.Stone => 80, Mat.Igneous => 90, Mat.Ore => 80, Mat.Wood => 50, _ => 5 };
            return s * (k == PartKind.Wall || k == PartKind.Pillar ? 1 : 0.5f);
        }
        public static float WearPerMonth(Mat m) => 1f / 12 / (m switch { Mat.Soil => 30, Mat.Gravel => 20, Mat.Wood => 60, Mat.Thatch => 8, _ => 300 });
        public const float Salvage = 0.8f;

        public static bool Solid(Part p) => p.Kind == PartKind.Wall || p.Kind == PartKind.Pillar || (p.Kind == PartKind.Door && !p.Open);

        public Part PartAt(int fx, int fy) { var p = Get(BigOf(fx, fy)); return p != null ? p.Parts[LocalOf(fx, fy)] : default; }
        bool SolidAt(int fx, int fy) => InFine(fx, fy) && Solid(PartAt(fx, fy));

        // 放构件：格里已有构件就放不了；顶要材料做得了顶。料由调用方备好（VolumeOf 立方米）
        public bool Place(int fx, int fy, PartKind kind, Mat m)
        {
            if (kind == PartKind.None || !InFine(fx, fy)) return false;
            if (kind == PartKind.Roof && Span(m) == 0) return false;
            var p = Touch(BigOf(fx, fy)); int k = LocalOf(fx, fy);
            if (p.Parts[k].Kind != PartKind.None) return false;
            p.Parts[k] = new Part { Kind = kind, M = m, Vol = VolumeOf(kind) };
            PartSignal(fx, fy, PartKind.None, kind, 60);
            if (Solid(p.Parts[k])) PushWaterOut(p, k);
            AfterPartsChanged(fx, fy);
            return true;
        }

        // 整个取走构件、不留料（构件变成东西时用，例如着火）；之后按支撑重算
        public Part TakePart(int fx, int fy)
        {
            var p = Get(BigOf(fx, fy)); if (p == null) return default;
            int k = LocalOf(fx, fy); var part = p.Parts[k];
            if (part.Kind == PartKind.None) return part;
            p.Parts[k] = default;
            AfterPartsChanged(fx, fy);
            return part;
        }

        // 拆：收回八成，两成落在原地
        public Dictionary<Mat, float> Remove(int fx, int fy)
        {
            var got = new Dictionary<Mat, float>();
            var p = Get(BigOf(fx, fy)); if (p == null) return got;
            int k = LocalOf(fx, fy); var part = p.Parts[k]; if (part.Kind == PartKind.None) return got;
            p.Parts[k] = default;
            PartSignal(fx, fy, part.Kind, PartKind.None, 60);
            Add(got, part.M, part.Vol * Salvage);
            PileRaw(p, k, part.M, part.Vol * (1 - Salvage));
            SyncBig(p);
            AfterPartsChanged(fx, fy);
            return got;
        }

        // 打：力大过坚固程度就坏，整个变成原地一堆料
        public bool Damage(int fx, int fy, float force)
        {
            var part = PartAt(fx, fy);
            if (part.Kind == PartKind.None || force < Strength(part.Kind, part.M)) return false;
            Break(fx, fy); PartSignal(fx, fy, part.Kind, PartKind.None, 85); AfterPartsChanged(fx, fy);
            return true;
        }

        public void SetDoor(int fx, int fy, bool open)
        {
            var p = Get(BigOf(fx, fy)); if (p == null) return;
            int k = LocalOf(fx, fy); if (p.Parts[k].Kind != PartKind.Door || p.Parts[k].Open == open) return;
            p.Parts[k].Open = open;
            Signals?.Emit(new Xianxia.Sense.Signal { X = fx + 0.5f, Y = fy + 0.5f, Sound = 45, Show = 1, What = new Xianxia.Sense.Change { Of = Xianxia.Sense.Subject.Cell, Id = fy * FW + fx, Prop = "Open", From = !open, To = open } });
            if (!open) PushWaterOut(p, k);
            AfterPartsChanged(fx, fy);
        }

        void Break(int fx, int fy)
        {
            var p = Get(BigOf(fx, fy)); int k = LocalOf(fx, fy); var part = p.Parts[k];
            p.Parts[k] = default;
            PileRaw(p, k, part.M, part.Vol);
            SyncBig(p);
        }

        void AfterPartsChanged(int fx, int fy) { CheckRoofs(fx, fy); RecomputeRooms(fx, fy); }

        // 支撑：以附近（±12 细格）的墙、柱为源，沿相连的顶做广度搜索；离支撑的步数超过本格材料跨度的顶塌下
        const int SupportReach = 12;
        void CheckRoofs(int fx, int fy)
        {
            var dist = new Dictionary<(int, int), int>(); var q = new Queue<(int, int)>();
            for (int x = fx - SupportReach; x <= fx + SupportReach; x++)
                for (int y = fy - SupportReach; y <= fy + SupportReach; y++)
                {
                    if (!InFine(x, y)) continue;
                    var k = PartAt(x, y).Kind;
                    if (k == PartKind.Wall || k == PartKind.Pillar) { dist[(x, y)] = 0; q.Enqueue((x, y)); }
                }
            while (q.Count > 0)
            {
                var (x, y) = q.Dequeue(); int d = dist[(x, y)];
                foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                {
                    if (!InFine(nx, ny) || dist.ContainsKey((nx, ny))) continue;
                    var part = PartAt(nx, ny);
                    if (part.Kind != PartKind.Roof || d + 1 > Span(part.M)) continue;
                    dist[(nx, ny)] = d + 1; q.Enqueue((nx, ny));
                }
            }
            for (int x = fx - SupportReach; x <= fx + SupportReach; x++)
                for (int y = fy - SupportReach; y <= fy + SupportReach; y++)
                    if (InFine(x, y) && PartAt(x, y).Kind == PartKind.Roof && !dist.ContainsKey((x, y))) Break(x, y);
        }

        // 每月：构件损耗（烂透了就塌），屋内气温向外面靠拢
        int _month = 1;
        public void Step(int month)
        {
            _month = month;
            var broke = new List<(int, int)>();
            foreach (var p in Patches.Values)
                for (int k = 0; k < Patch.NN; k++)
                {
                    if (p.Parts[k].Kind == PartKind.None) continue;
                    p.Parts[k].Wear += WearPerMonth(p.Parts[k].M);
                    if (p.Parts[k].Wear >= 1) broke.Add((p.Big % WorldField.GW * N + k % N, p.Big / WorldField.GW * N + k / N));
                }
            foreach (var (x, y) in broke) { Break(x, y); AfterPartsChanged(x, y); }
            StepRooms(month);
        }

        // ---------- 屋子（封闭空间） ----------
        //   以实心格（墙、柱、关着的门）为边界填色：填不到没动过的大格、地图外、也没超过 MaxRoom 格，而且每格都有顶的一片，就是一间屋子
        public sealed class Room { public int Id; public List<(int x, int y)> Cells = new List<(int, int)>(); public float Temp, K; }
        public readonly Dictionary<int, Room> Rooms = new Dictionary<int, Room>();
        int _nextRoom = 1;
        public const int MaxRoom = 400;
        public static float TempK(Mat m) => m switch { Mat.Soil => 0.4f, Mat.Gravel => 0.45f, Mat.Wood => 0.5f, Mat.Thatch => 0.6f, _ => 0.25f };   // 屋内每月向外面气温靠拢差值的比例

        public int RoomAt(int fx, int fy) { var p = Get(BigOf(fx, fy)); return p != null ? p.Room[LocalOf(fx, fy)] : 0; }
        public bool Sheltered(int fx, int fy) => RoomAt(fx, fy) > 0;
        public float RoomTemp(int id) => Rooms.TryGetValue(id, out var r) ? r.Temp : float.NaN;

        void RecomputeRooms(int fx, int fy)
        {
            const int R = 22;   // 改动点周围这一片
            // 先拆掉这一片里已有的屋子（整间拆，免得半间）
            var seeds = new List<(int, int)>();
            for (int x = fx - R; x <= fx + R; x++)
                for (int y = fy - R; y <= fy + R; y++)
                {
                    if (!InFine(x, y)) continue;
                    var p = Get(BigOf(x, y)); if (p == null) continue;
                    int id = p.Room[LocalOf(x, y)];
                    if (id > 0 && Rooms.TryGetValue(id, out var old))
                    {
                        foreach (var (cx, cy) in old.Cells) { var pc = Get(BigOf(cx, cy)); pc.Room[LocalOf(cx, cy)] = 0; seeds.Add((cx, cy)); }
                        Rooms.Remove(id);
                    }
                    seeds.Add((x, y));
                }
            var seen = new HashSet<(int, int)>();
            foreach (var (sx, sy) in seeds)
            {
                if (seen.Contains((sx, sy)) || !InFine(sx, sy) || Get(BigOf(sx, sy)) == null || SolidAt(sx, sy)) continue;
                var cells = new List<(int, int)>(); var q = new Queue<(int, int)>(); bool open = false;
                q.Enqueue((sx, sy)); seen.Add((sx, sy));
                while (q.Count > 0)
                {
                    var (x, y) = q.Dequeue(); cells.Add((x, y));
                    if (PartAt(x, y).Kind != PartKind.Roof) open = true;
                    if (cells.Count > MaxRoom) { open = true; break; }
                    foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                    {
                        if (!InFine(nx, ny) || Get(BigOf(nx, ny)) == null) { open = true; continue; }
                        if (SolidAt(nx, ny) || seen.Contains((nx, ny))) continue;
                        seen.Add((nx, ny)); q.Enqueue((nx, ny));
                    }
                }
                if (open) continue;
                var room = new Room { Id = _nextRoom++, Cells = cells };
                // 墙的保温：围着这间屋的实心格材料的平均靠拢比例
                float ks = 0; int kn = 0;
                foreach (var (x, y) in cells)
                    foreach (var (nx, ny) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                        if (SolidAt(nx, ny)) { ks += TempK(PartAt(nx, ny).M); kn++; }
                room.K = kn > 0 ? ks / kn : 1;
                var (c0x, c0y) = cells[0];
                room.Temp = _c != null ? _c.Temp(BigOf(c0x, c0y), _month) : 0;
                foreach (var (x, y) in cells) Get(BigOf(x, y)).Room[LocalOf(x, y)] = room.Id;
                Rooms[room.Id] = room;
            }
        }

        void StepRooms(int month)
        {
            if (_c == null) return;
            foreach (var r in Rooms.Values)
            {
                var (x, y) = r.Cells[0];
                r.Temp += r.K * (_c.Temp(BigOf(x, y), month) - r.Temp);
            }
        }

        // 2a：构件变了发信号（声音、看得见的变化）
        void PartSignal(int fx, int fy, PartKind from, PartKind to, float db)
        {
            if (Signals == null) return;
            Signals.Emit(new Xianxia.Sense.Signal { X = fx + 0.5f, Y = fy + 0.5f, Sound = db, Show = 1.5f,
                What = new Xianxia.Sense.Change { Of = Xianxia.Sense.Subject.Cell, Id = fy * FW + fx, Prop = "Parts", From = from, To = to } });
        }
        // 2a：声音、灵气、气味穿过一格实心构件衰减多少：墙材料定（dB）；灵气、气味走空气，同 WallPerm
        public static float WallDb(Part p) => !Solid(p) ? 0 : p.Kind == PartKind.Door ? 20 : p.M switch { Mat.Stone => 45, Mat.Igneous => 45, Mat.Ore => 45, Mat.Soil => 35, Mat.Gravel => 35, Mat.Wood => 25, Mat.Thatch => 12, _ => 30 };

        // 两点之间有没有被实心格挡住（不算两端），给阶段 2 的视线、声音用
        public bool LineBlocked(int ax, int ay, int bx, int by)
        {
            int dx = Math.Abs(bx - ax), dy = -Math.Abs(by - ay), sx = ax < bx ? 1 : -1, sy = ay < by ? 1 : -1, err = dx + dy, x = ax, y = ay;
            while (true)
            {
                if ((x != ax || y != ay) && (x != bx || y != by) && SolidAt(x, y)) return true;
                if (x == bx && y == by) return false;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x += sx; }
                if (e2 <= dx) { err += dx; y += sy; }
            }
        }
    }
}
