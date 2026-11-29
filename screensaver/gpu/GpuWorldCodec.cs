using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Znake.Gpu
{
    internal static class GpuWorldCodec
    {
        private const uint Magic = 0x47505557u; // "WUPG"
        private const int Version = 1;

        private const byte SecWorld = 1;
        private const byte SecSnakes = 2;
        private const byte SecFruits = 3;
        private const byte SecEggs = 4;
        private const byte SecImprints = 5;
        private const byte SecVines = 6;

        internal static byte[] Pack(World world)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Magic);
                writer.Write(Version);
                writer.Write(0u); // checksum placeholder
                writer.Write((uint)0); // section count placeholder

                var sections = new List<(byte id, byte[] data)>();
                sections.Add((SecWorld, WriteWorldSection(world)));
                sections.Add((SecSnakes, WriteSnakesSection(world)));
                sections.Add((SecFruits, WriteFruitsSection(world)));
                sections.Add((SecEggs, WriteEggsSection(world)));
                sections.Add((SecImprints, WriteImprintsSection(world)));
                sections.Add((SecVines, WriteVinesSection(world)));

                stream.Position = 12;
                writer.Write((uint)sections.Count);
                stream.Position = stream.Length;

                foreach (var section in sections)
                {
                    writer.Write(section.id);
                    writer.Write((uint)section.data.Length);
                    writer.Write(section.data);
                }

                uint checksum = Checksum(stream.GetBuffer(), 0, (int)stream.Length);
                stream.Position = 8;
                writer.Write(checksum);

                return stream.ToArray();
            }
        }

        private static uint Checksum(byte[] data, int offset, int length)
        {
            uint hash = 2166136261u;
            for (int i = offset; i < offset + length; i++)
            {
                hash ^= data[i];
                hash *= 16777619u;
            }
            return hash;
        }

        private static void WriteLong(BinaryWriter writer, long value)
        {
            writer.Write(unchecked((uint)value));
            writer.Write(unchecked((uint)(value >> 32)));
        }

        private static long ReadLong(BinaryReader reader)
        {
            uint low = reader.ReadUInt32();
            uint high = reader.ReadUInt32();
            return unchecked((long)((ulong)high << 32) | low);
        }

        private static byte[] WriteWorldSection(World world)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(world.Width);
                writer.Write(world.Height);
                writer.Write(world.RandomState);
                writer.Write(world.Ticks);
                writer.Write(world.NextId);
                writer.Write(world.NextLayerOrder);
                writer.Write(world.GeneEditStep);
                writer.Write(world.ShowActive ? 1 : 0);
                writer.Write(world.ShowComplete ? 1 : 0);
                writer.Write(world.ShowMoves);
                writer.Write(world.ShowCastSize);
                writer.Write(world.ShowGoal);
                writer.Write(world.ShowSeed);
                writer.Write(world.ShowSeconds);
                writer.Write(world.ShowNoRespawn ? 1 : 0);
                writer.Write(world.ShowUntilExtinction ? 1 : 0);
                writer.Write(world.ShowLogOffset);
                writer.Write(world.ArenaCleared ? 1 : 0);
                writer.Write(world.FallingDamage ? 1 : 0);
                writer.Write(world.FlashFallLanding ? 1 : 0);
                writer.Write(world.WidgetSquare);
                writer.Write(world.WidgetFullScreen ? 1 : 0);
                writer.Write(world.WidgetAnchor.HasValue ? 1 : 0);
                if (world.WidgetAnchor.HasValue)
                {
                    writer.Write(world.WidgetAnchor.Value.X);
                    writer.Write(world.WidgetAnchor.Value.Y);
                }
                WriteNullableString(writer, world.SourceRunFolder);
                writer.Write(world.SourceRunTick.HasValue ? 1 : 0);
                if (world.SourceRunTick.HasValue) WriteLong(writer, world.SourceRunTick.Value);
                WriteSquareUses(writer, world.SquareUses);
                WriteBrowserBerryOptions(writer, world.BrowserBerryRules);
                return stream.ToArray();
            }
        }

        private static void WriteNullableString(BinaryWriter writer, string value)
        {
            if (value == null) { writer.Write((byte)0); return; }
            writer.Write((byte)1);
            var bytes = System.Text.Encoding.UTF8.GetBytes(value);
            writer.Write((ushort)bytes.Length);
            writer.Write(bytes);
        }

        private static void WriteSquareUses(BinaryWriter writer, Dictionary<Cell, SquareUse> uses)
        {
            if (uses == null) { writer.Write((int)-1); return; }
            writer.Write(uses.Count);
            foreach (var entry in uses)
            {
                writer.Write(entry.Key.X);
                writer.Write(entry.Key.Y);
                var use = entry.Value;
                writer.Write(use.Uses);
                writer.Write(use.ReadyAt);
            }
        }

        private static void WriteBrowserBerryOptions(BinaryWriter writer, BrowserBerryOptions rules)
        {
            if (rules == null) { writer.Write((byte)0); return; }
            writer.Write((byte)1);
            writer.Write(rules.Walls ? 1 : 0);
            writer.Write(rules.PreferBerryColors ? 1 : 0);
            writer.Write(rules.LifelongBond ? 1 : 0);
        }

        private static byte[] WriteSnakesSection(World world)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(world.Snakes.Count);
                foreach (Snake snake in world.Snakes)
                {
                    WriteSnake(writer, snake);
                }
                return stream.ToArray();
            }
        }

        private static void WriteSnake(BinaryWriter writer, Snake snake)
        {
            writer.Write(snake.Id);
            writer.Write(snake.IsResident ? 1 : 0);
            WriteGenome(writer, snake.Genes);
            writer.Write((double[])snake.Learned);
            writer.Write(snake.Body.Count);
            foreach (Cell c in snake.Body) { writer.Write(c.X); writer.Write(c.Y); }
            writer.Write(snake.LayerOrder == null ? 0 : snake.LayerOrder.Count);
            if (snake.LayerOrder != null)
                foreach (long o in snake.LayerOrder) WriteLong(writer, o);
            writer.Write(snake.SegmentOpacities == null ? 0 : snake.SegmentOpacities.Count);
            if (snake.SegmentOpacities != null)
                foreach (double? o in snake.SegmentOpacities) { writer.Write(o.HasValue ? 1 : 0); if (o.HasValue) writer.Write(o.Value); }
            writer.Write(snake.FruitGrowthAwards == null ? 0 : snake.FruitGrowthAwards.Count);
            if (snake.FruitGrowthAwards != null)
                foreach (var a in snake.FruitGrowthAwards) { WriteLong(writer, (long)a.WholeSquares); writer.Write(a.PartialSquare); }
            writer.Write(snake.RecentPath.Count);
            foreach (Cell c in snake.RecentPath) { writer.Write(c.X); writer.Write(c.Y); }
            writer.Write(snake.LargestLength);
            writer.Write(snake.Heading);
            WriteRgb(writer, snake.Skin);
            writer.Write(snake.BirthColor.HasValue ? 1 : 0);
            if (snake.BirthColor.HasValue) WriteRgb(writer, snake.BirthColor.Value);
            writer.Write(snake.MutatedChannels.HasValue ? (byte)snake.MutatedChannels.Value : (byte)0);
            writer.Write(snake.Energy);
            writer.Write(snake.Saving ? 1 : 0);
            writer.Write(snake.PendingGrowth);
            writer.Write(snake.Stress);
            writer.Write(snake.SmoothedStress.HasValue ? 1 : 0);
            if (snake.SmoothedStress.HasValue) writer.Write(snake.SmoothedStress.Value);
            writer.Write(snake.SaturatedFor);
            writer.Write(snake.Assimilation);
            WriteRgb(writer, snake.StressColor);
            writer.Write(snake.HasStressColor ? 1 : 0);
            writer.Write(snake.DifferentFor);
            WriteRgb(writer, snake.DriftColor);
            writer.Write(snake.Speed);
            writer.Write(snake.Motion);
            writer.Write(snake.SprintRemaining);
            writer.Write(snake.Exiting ? 1 : 0);
            writer.Write(snake.Entering ? 1 : 0);
            writer.Write(snake.StaysInArena ? 1 : 0);
            writer.Write(snake.LaidEggAtLength ? 1 : 0);
            writer.Write(snake.DependentParentId.HasValue ? 1 : 0);
            if (snake.DependentParentId.HasValue) WriteLong(writer, snake.DependentParentId.Value);
            writer.Write(snake.ReachedParent ? 1 : 0);
            writer.Write(snake.SplitHeadOpacity.HasValue ? 1 : 0);
            if (snake.SplitHeadOpacity.HasValue) writer.Write(snake.SplitHeadOpacity.Value);
            writer.Write(snake.SplitTailOpacity.HasValue ? 1 : 0);
            if (snake.SplitTailOpacity.HasValue) writer.Write(snake.SplitTailOpacity.Value);
            writer.Write(snake.IdleColorSeconds.HasValue ? 1 : 0);
            if (snake.IdleColorSeconds.HasValue) writer.Write(snake.IdleColorSeconds.Value);
            writer.Write(snake.TailGrowthWait.HasValue ? 1 : 0);
            if (snake.TailGrowthWait.HasValue) writer.Write(snake.TailGrowthWait.Value);
            writer.Write(snake.ConsecutiveMissedMoves);
            writer.Write(snake.HighStressSeconds);
            writer.Write(snake.RecentStressSpike);
            writer.Write(snake.LastFruitTick.HasValue ? 1 : 0);
            if (snake.LastFruitTick.HasValue) WriteLong(writer, snake.LastFruitTick.Value);
            writer.Write(snake.LastFruitWasPoisonous ? 1 : 0);
            writer.Write(snake.Moves);
            writer.Write((int)snake.Mood);
            writer.Write((int)snake.LastMovingGene);
        }

        private static void WriteGenome(BinaryWriter writer, Genome genome)
        {
            var values = genome.Values;
            writer.Write(values.Length);
            foreach (double v in values) writer.Write(v);
        }

        private static void WriteRgb(BinaryWriter writer, Rgb c)
        {
            writer.Write(c.R); writer.Write(c.G); writer.Write(c.B);
        }

        private static byte[] WriteFruitsSection(World world)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(world.Fruits.Count);
                foreach (Fruit fruit in world.Fruits)
                {
                    writer.Write(fruit.Id);
                    writer.Write(fruit.VineId);
                    writer.Write(fruit.Position.X);
                    writer.Write(fruit.Position.Y);
                    WriteRgb(writer, fruit.Tone);
                    WriteGenome(writer, fruit.Genes);
                    writer.Write(fruit.Remaining);
                    writer.Write(fruit.Antifruit ? 1 : 0);
                }
                return stream.ToArray();
            }
        }

        private static byte[] WriteEggsSection(World world)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(world.Eggs == null ? 0 : world.Eggs.Count);
                if (world.Eggs == null) return stream.ToArray();
                foreach (var entry in world.Eggs)
                {
                    WriteLong(writer, entry.Key);
                    var egg = entry.Value;
                    writer.Write(egg.Position.X);
                    writer.Write(egg.Position.Y);
                    WriteLong(writer, egg.DueUtcTicks);
                    WriteGenome(writer, egg.Parent.Genes);
                    WriteRgb(writer, egg.Parent.BirthColor);
                }
                return stream.ToArray();
            }
        }

        private static byte[] WriteImprintsSection(World world)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(world.Imprints.Count);
                foreach (var entry in world.Imprints)
                {
                    writer.Write(entry.Key.X);
                    writer.Write(entry.Key.Y);
                    WriteRgb(writer, entry.Value.Color);
                    writer.Write(entry.Value.Alpha);
                }
                return stream.ToArray();
            }
        }

        private static byte[] WriteVinesSection(World world)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(world.Vines.Count);
                foreach (Vine vine in world.Vines)
                {
                    writer.Write(vine.Id);
                    WriteGenome(writer, vine.Genes);
                    WriteRgb(writer, vine.FruitColor);
                    writer.Write(vine.NextFruitIn);
                    writer.Write(vine.Inactive ? 1 : 0);
                    writer.Write(vine.LastSquare1.HasValue ? 1 : 0);
                    if (vine.LastSquare1.HasValue) { writer.Write(vine.LastSquare1.Value.X); writer.Write(vine.LastSquare1.Value.Y); }
                    writer.Write(vine.LastSquare2.HasValue ? 1 : 0);
                    if (vine.LastSquare2.HasValue) { writer.Write(vine.LastSquare2.Value.X); writer.Write(vine.LastSquare2.Value.Y); }
                    writer.Write(vine.TurnsSinceFruitOrDeath);
                    writer.Write(vine.Squares.Count);
                    foreach (var square in vine.Squares)
                    {
                        writer.Write(square.Position.X);
                        writer.Write(square.Position.Y);
                        WriteRgb(writer, square.Tone);
                        writer.Write(square.Nutrients);
                        writer.Write(square.Peak);
                    }
                }
                return stream.ToArray();
            }
        }
    }
}
