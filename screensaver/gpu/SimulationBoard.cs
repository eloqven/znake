using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Znake.Headless
{
    internal static class SimulationBoard
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct LayerSegment
        {
            public uint Cell, OrderLow, OrderHigh;
        }

        [DllImport("ZnakeGpuProbe.dll", EntryPoint = "ZnakeBoardLayersV2", ExactSpelling = true,
            CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]
        private static extern int ReadLayers(string adapter, [In] LayerSegment[] segments, uint segmentCount,
            [In] uint[] heads, uint headCount, uint cellCount, [Out] uint[] values,
            out double computeMs, out double readbackMs, [Out] StringBuilder error, uint capacity);

        internal static string VerifyCheckpoint(string adapter, string folder)
        {
            World world;
            using (StateStore store = StateStore.OpenCommitted(Path.GetFullPath(folder)))
                world = store.Load(DateTime.UtcNow, false, false);
            world.EnsureLayers();

            int cellCount = checked(world.Width * world.Height);
            var segments = new List<LayerSegment>();
            var headOffsets = new List<uint>();
            var headSnakes = new List<Snake>();
            foreach (Snake snake in world.Snakes)
            {
                for (int index = 0; index < snake.Body.Count; index++)
                {
                    Cell point = snake.Body[index];
                    if (!world.Contains(point)) continue;
                    if (index == 0)
                    {
                        headOffsets.Add((uint)segments.Count);
                        headSnakes.Add(snake);
                    }

                    int cell = point.Y * world.Width + point.X;
                    long order = snake.LayerOrder[index];
                    segments.Add(new LayerSegment
                    {
                        Cell = (uint)cell,
                        OrderLow = unchecked((uint)order),
                        OrderHigh = unchecked((uint)(order >> 32))
                    });
                }
            }

            var actual = new uint[checked(cellCount + headOffsets.Count)];
            var error = new StringBuilder(2048);
            double computeMs, readbackMs;
            int exit = ReadLayers(adapter, segments.ToArray(), (uint)segments.Count, headOffsets.ToArray(),
                (uint)headOffsets.Count, (uint)cellCount, actual, out computeMs, out readbackMs,
                error, (uint)error.Capacity);
            if (exit != 0) throw new InvalidOperationException(error.ToString());

            for (int cell = 0; cell < cellCount; cell++)
            {
                var point = new Cell(cell % world.Width, cell / world.Width);
                if (actual[cell] != (uint)world.LandingLayer(point))
                    throw new InvalidDataException("GPU landing layer differs at cell " + point.X + "," + point.Y + ".");
            }
            for (int head = 0; head < headSnakes.Count; head++)
                if (actual[cellCount + head] != (uint)world.HeadLayer(headSnakes[head]))
                    throw new InvalidDataException("GPU head layer differs for snake " + headSnakes[head].Id + ".");

            return String.Format(CultureInfo.InvariantCulture,
                "{0} matched {1} cell heights and {2} head layers at tick {3} ({4} starting snakes, {5} on-board segments).\n" +
                "GPU layer computation {6:0.000} ms, readback {7:0.000} ms.",
                adapter, cellCount, headOffsets.Count, world.Ticks, world.ShowCastSize, segments.Count,
                computeMs, readbackMs);
        }
    }
}
