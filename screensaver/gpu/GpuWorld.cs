using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Znake.Gpu
{
    // C# mirror of the HLSL GpuSnake / GpuCell / output structs.
    // Field order and types must match screensaver/gpu/SimulationTurns.hlsl exactly
    // so the structured-buffer strides line up.
    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct GpuSnakeCs
    {
        public uint id;
        public uint resident;
        public fixed double genes[45];
        public fixed double learned[45];
        public uint bodyCount;
        public fixed uint bodyX[64];
        public fixed uint bodyY[64];
        public uint heading;
        public double energy;
        public double stress;
        public double speed;
        public double motion;
        public double sprintRemaining;
        public uint moves;
        public uint pendingGrowth;
        public double skinR, skinG, skinB;
        public double highStressSeconds;
        public double recentStressSpike;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct GpuCellCs
    {
        public uint occupantSnakeId;
        public uint layerOrderLow;
        public uint layerOrderHigh;
        public uint segmentCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct GpuSnakeOutCs
    {
        // Must match HLSL GpuSnakeOut in SimulationTurns.hlsl exactly (field order + types).
        // Padding field antifruitPad keeps double alignment (C# SequentialLayout pads before doubles;
        // HLSL structured buffers are tightly packed, so both sides must match).
        public uint id;
        public uint resident;
        public fixed double genes[45];
        public fixed double learned[45];
        public uint bodyCount;
        public fixed uint bodyX[64];
        public fixed uint bodyY[64];
        public uint heading;
        public double energy;
        public double stress;
        public double speed;
        public double motion;
        public double sprintRemaining;
        public uint moves;
        public uint pendingGrowth;
        public double skinR, skinG, skinB;
        public uint ateFruitId;
        public uint ateFruit;
        public uint antifruit;
        public uint antifruitPad;
        public double highStressSeconds;
        public double recentStressSpike;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct GpuCellOutCs
    {
        public uint cellIndex;
        public uint occupantSnakeId;
        public uint layerOrderLow;
        public uint layerOrderHigh;
        public uint segmentCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct GpuFruitCs
    {
        public uint id;
        public uint posX, posY;
        public double toneR, toneG, toneB;
        public double remaining;
        public uint vineId;
        public uint antifruit;          // 1 if antifruit (poisonous to non-matching snakes)
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct GpuFruitOutCs
    {
        public uint fruitId;
        public uint eaten;
        public uint antifruit;
    }

    // ---- Vine structs (must match HLSL GpuVine / GpuVineOut exactly) ----

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct GpuVineCs
    {
        public uint id;
        public fixed double genes[45];
        public double fruitColorR, fruitColorG, fruitColorB;
        public double nextFruitIn;
        public uint squareCount;
        public fixed uint squareX[64];
        public fixed uint squareY[64];
        public fixed double squareToneR[64];
        public fixed double squareToneG[64];
        public fixed double squareToneB[64];
        public fixed double squareNutrients[64];
        public fixed double squarePeak[64];
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct GpuVineOutCs
    {
        public uint id;
        public uint squareCount;
        public fixed uint squareX[64];
        public fixed uint squareY[64];
        public fixed double squareToneR[64];
        public fixed double squareToneG[64];
        public fixed double squareToneB[64];
        public fixed double squareNutrients[64];
        public fixed double squarePeak[64];
        public double fruitColorR, fruitColorG, fruitColorB;
        public double nextFruitIn;
        public uint spawnedFruitId;
        public uint spawnedFruitX, spawnedFruitY;
        public double spawnedFruitToneR, spawnedFruitToneG, spawnedFruitToneB;
        public uint spawnedSnake;
        public uint spawnedSnakeX, spawnedSnakeY, spawnedSnakeHeading;
    }

    internal static class GpuWorld
    {
        internal const int MaxBody = 64;
        internal const int MaxVineSquares = 64;
        internal const int GeneCount = 45;

        internal static unsafe byte[] PackSnakes(IList<Snake> snakes)
        {
            var arr = new GpuSnakeCs[snakes.Count];
            for (int s = 0; s < snakes.Count; ++s)
            {
                var snake = snakes[s];
                var g = new GpuSnakeCs();
                g.id = (uint)snake.Id;
                g.resident = snake.IsResident ? 1u : 0u;
                for (int i = 0; i < GeneCount; ++i) g.genes[i] = snake.Genes[(Gene)i];
                for (int i = 0; i < GeneCount; ++i) g.learned[i] = snake.Learned[i];
                g.bodyCount = (uint)snake.Body.Count;
                for (int i = 0; i < MaxBody; ++i)
                {
                    g.bodyX[i] = i < snake.Body.Count ? (uint)snake.Body[i].X : 0u;
                    g.bodyY[i] = i < snake.Body.Count ? (uint)snake.Body[i].Y : 0u;
                }
                g.heading = (uint)snake.Heading;
                g.energy = snake.Energy;
                g.stress = snake.Stress;
                g.speed = snake.Speed;
                g.motion = snake.Motion;
                g.sprintRemaining = snake.SprintRemaining;
                g.moves = (uint)snake.Moves;
                g.pendingGrowth = (uint)snake.PendingGrowth;
                g.skinR = snake.Skin.R;
                g.skinG = snake.Skin.G;
                g.skinB = snake.Skin.B;
                g.highStressSeconds = snake.HighStressSeconds;
                g.recentStressSpike = snake.RecentStressSpike;
                arr[s] = g;
            }
            return StructArrayToBytes(arr);
        }

        internal static byte[] PackField(ColorGrid grid)
        {
            var data = new double[grid.Width * grid.Height * 3];
            int idx = 0;
            for (int y = 0; y < grid.Height; ++y)
                for (int x = 0; x < grid.Width; ++x)
                {
                    var c = grid[new Cell(x, y)];
                    data[idx++] = c.R;
                    data[idx++] = c.G;
                    data[idx++] = c.B;
                }
            return DoublesToBytes(data);
        }

        internal static byte[] PackCells(int width, int height, IList<Snake> snakes)
        {
            var cells = new GpuCellCs[width * height];
            for (int s = 0; s < snakes.Count; ++s)
            {
                var snake = snakes[s];
                for (int b = 0; b < snake.Body.Count; ++b)
                {
                    var c = snake.Body[b];
                    if (c.X < 0 || c.X >= width || c.Y < 0 || c.Y >= height) continue;
                    int ci = c.Y * width + c.X;
                    cells[ci].occupantSnakeId = (uint)(s + 1);
                    cells[ci].segmentCount++;
                    if (snake.LayerOrder != null && b < snake.LayerOrder.Count)
                    {
                        long order = snake.LayerOrder[b];
                        cells[ci].layerOrderLow = (uint)order;
                        cells[ci].layerOrderHigh = (uint)(order >> 32);
                    }
                }
            }
            return StructArrayToBytes(cells);
        }

        internal static byte[] PackFruits(IList<Fruit> fruits)
        {
            var arr = new GpuFruitCs[fruits.Count];
            for (int f = 0; f < fruits.Count; ++f)
            {
                var fruit = fruits[f];
                var g = new GpuFruitCs();
                g.id = (uint)fruit.Id;
                g.posX = (uint)fruit.Position.X;
                g.posY = (uint)fruit.Position.Y;
                g.toneR = fruit.Tone.R;
                g.toneG = fruit.Tone.G;
                g.toneB = fruit.Tone.B;
                g.remaining = fruit.Remaining;
                g.vineId = (uint)fruit.VineId;
                g.antifruit = fruit.Antifruit ? 1u : 0u;
                arr[f] = g;
            }
            return StructArrayToBytes(arr);
        }

        internal static byte[] PackFruitOut(int count)
        {
            var arr = new GpuFruitOutCs[count];
            for (int f = 0; f < count; ++f) { arr[f].fruitId = 0u; arr[f].eaten = 0u; arr[f].antifruit = 0u; }
            return StructArrayToBytes(arr);
        }

        internal static void UnpackFruitOut(byte[] data, IList<Fruit> fruits, IList<uint> eatenIndices, IList<uint> antifruitIndices)
        {
            var outs = BytesToStructArray<GpuFruitOutCs>(data);
            for (int f = 0; f < outs.Length && f < fruits.Count; ++f)
            {
                if (outs[f].eaten != 0u)
                {
                    eatenIndices.Add((uint)f);
                    if (outs[f].antifruit != 0u)
                        antifruitIndices.Add((uint)f);
                }
            }
        }

        internal static unsafe void UnpackSnakesOut(byte[] data, IList<Snake> snakes)
        {
            var outs = BytesToStructArray<GpuSnakeOutCs>(data);
            for (int s = 0; s < snakes.Count && s < outs.Length; ++s)
            {
                var o = outs[s];
                var snake = snakes[s];
                snake.Energy = o.energy;
                snake.Stress = o.stress;
                snake.Speed = o.speed;
                snake.Motion = o.motion;
                snake.SprintRemaining = o.sprintRemaining;
                snake.Moves = (int)o.moves;
                snake.PendingGrowth = (int)o.pendingGrowth;
                snake.Heading = (int)o.heading;
                snake.HighStressSeconds = o.highStressSeconds;
                snake.RecentStressSpike = o.recentStressSpike;
                // o.antifruit: GPU-reported antifruit consumption; caller applies effect.
                var body = new List<Cell>();
                for (int b = 0; b < o.bodyCount && b < MaxBody; ++b)
                    body.Add(new Cell((int)o.bodyX[b], (int)o.bodyY[b]));
                snake.Body = body;
                snake.LargestLength = Math.Max(snake.LargestLength, body.Count);
                // RecentPath must be non-empty and consistent with Body (ValidSnake check).
                snake.RecentPath = new List<Cell>(body);
                snake.RecentPath.Reverse();
                // LayerOrder must match Body.Count exactly (ValidSnake check when NextLayerOrder > 0).
                // The GPU does not output LayerOrder, so regenerate it from Body.Count.
                if (snake.LayerOrder == null) snake.LayerOrder = new List<long>(body.Count);
                else snake.LayerOrder.Clear();
                long order = body.Count;
                for (int b = body.Count - 1; b >= 0; b--)
                    snake.LayerOrder.Add(order--);
                if (snake.SegmentOpacities != null)
                {
                    while (snake.SegmentOpacities.Count < body.Count) snake.SegmentOpacities.Add(1.0);
                    while (snake.SegmentOpacities.Count > body.Count) snake.SegmentOpacities.RemoveAt(snake.SegmentOpacities.Count - 1);
                    for (int b = 0; b < snake.SegmentOpacities.Count; b++)
                    {
                        var op = snake.SegmentOpacities[b];
                        if (!op.HasValue || op.Value <= 0 || op.Value > 1)
                            snake.SegmentOpacities[b] = 1.0;
                    }
                }
                if (snake.Energy < 0) snake.Energy = 0;
                if (snake.Stress < 0) snake.Stress = 0;
                if (snake.Motion >= 1.0) snake.Motion = 0.99;
                if (snake.Speed > 50.0) snake.Speed = 50.0;
                if (snake.Speed < 0) snake.Speed = 0;
            }
        }

        internal static unsafe byte[] PackVines(IList<Vine> vines)
        {
            var arr = new GpuVineCs[vines.Count];
            for (int v = 0; v < vines.Count; ++v)
            {
                var vine = vines[v];
                var g = new GpuVineCs();
                g.id = (uint)vine.Id;
                for (int i = 0; i < GeneCount; ++i) g.genes[i] = vine.Genes[(Gene)i];
                g.fruitColorR = vine.FruitColor.R;
                g.fruitColorG = vine.FruitColor.G;
                g.fruitColorB = vine.FruitColor.B;
                g.nextFruitIn = vine.NextFruitIn;
                g.squareCount = (uint)vine.Squares.Count;
                for (int b = 0; b < MaxVineSquares; ++b)
                {
                    if (b < vine.Squares.Count)
                    {
                        var sq = vine.Squares[b];
                        g.squareX[b] = (uint)sq.Position.X;
                        g.squareY[b] = (uint)sq.Position.Y;
                        g.squareToneR[b] = sq.Tone.R;
                        g.squareToneG[b] = sq.Tone.G;
                        g.squareToneB[b] = sq.Tone.B;
                        g.squareNutrients[b] = sq.Nutrients;
                        g.squarePeak[b] = sq.Peak;
                    }
                    else
                    {
                        g.squareX[b] = 0u; g.squareY[b] = 0u;
                        g.squareToneR[b] = 0; g.squareToneG[b] = 0; g.squareToneB[b] = 0;
                        g.squareNutrients[b] = 0; g.squarePeak[b] = 0;
                    }
                }
                arr[v] = g;
            }
            return StructArrayToBytes(arr);
        }

        // Simple result structs for C# 4.0 compatibility (no named tuples).
        internal struct SpawnedFruit { public long VineId; public uint X, Y; public double ToneR, ToneG, ToneB; }
        internal struct SpawnedSnake { public long VineId; public uint X, Y, Heading; }

        internal static unsafe void UnpackVinesOut(byte[] data, IList<Vine> vines,
            out List<SpawnedFruit> spawnedFruits, out List<SpawnedSnake> spawnedSnakes)
        {
            spawnedFruits = new List<SpawnedFruit>();
            spawnedSnakes = new List<SpawnedSnake>();
            var outs = BytesToStructArray<GpuVineOutCs>(data);
            for (int v = 0; v < vines.Count && v < outs.Length; ++v)
            {
                var o = outs[v];
                var vine = vines[v];
                vine.Squares.Clear();
                for (uint b = 0; b < o.squareCount && b < 64; ++b)
                {
                    vine.Squares.Add(new VineSquare(
                        new Cell((int)o.squareX[b], (int)o.squareY[b]),
                        new Rgb(o.squareToneR[b], o.squareToneG[b], o.squareToneB[b]),
                        o.squareNutrients[b]));
                    vine.Squares[vine.Squares.Count - 1].Peak = o.squarePeak[b];
                }
                vine.NextFruitIn = o.nextFruitIn;
                vine.FruitColor = new Rgb(o.fruitColorR, o.fruitColorG, o.fruitColorB);

                if (o.spawnedFruitId != 0u)
                    spawnedFruits.Add(new SpawnedFruit { VineId = vine.Id, X = o.spawnedFruitX, Y = o.spawnedFruitY,
                        ToneR = o.spawnedFruitToneR, ToneG = o.spawnedFruitToneG, ToneB = o.spawnedFruitToneB });
                if (o.spawnedSnake != 0u)
                    spawnedSnakes.Add(new SpawnedSnake { VineId = vine.Id, X = o.spawnedSnakeX, Y = o.spawnedSnakeY, Heading = o.spawnedSnakeHeading });
            }
        }

        private static byte[] StructArrayToBytes<T>(T[] arr) where T : struct
        {
            int stride = Marshal.SizeOf<T>();
            var bytes = new byte[arr.Length * stride];
            GCHandle handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                IntPtr ptr = handle.AddrOfPinnedObject();
                for (int i = 0; i < arr.Length; ++i)
                {
                    Marshal.StructureToPtr(arr[i], ptr + i * stride, false);
                }
            }
            finally
            {
                handle.Free();
            }
            return bytes;
        }

        private static T[] BytesToStructArray<T>(byte[] bytes) where T : struct
        {
            int stride = Marshal.SizeOf<T>();
            int count = bytes.Length / stride;
            var arr = new T[count];
            GCHandle handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                IntPtr ptr = handle.AddrOfPinnedObject();
                for (int i = 0; i < count; ++i)
                    arr[i] = Marshal.PtrToStructure<T>(ptr + i * stride);
            }
            finally
            {
                handle.Free();
            }
            return arr;
        }

        private static byte[] DoublesToBytes(double[] values)
        {
            var bytes = new byte[values.Length * 8];
            Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
            return bytes;
        }
    }
}
