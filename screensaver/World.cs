using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.Serialization;

namespace Znake
{
    [DataContract]
    internal sealed class World
    {
        public const double StepSeconds = 0.08;
        public const long ShowTarget = 10000001;
        public const int OpeningCast = 55;
        internal const double OverlapOpacity = 0.88;
        private const double ImprintHalfLife = 106;
        [DataMember] public int Width;
        [DataMember] public int Height;
        [DataMember] public uint RandomState;
        [DataMember] public long Ticks;
        [DataMember] public long NextId = 1;
        [DataMember] public List<Snake> Snakes = new List<Snake>();
        [DataMember] public List<Vine> Vines = new List<Vine>();
        [DataMember] public List<Fruit> Fruits = new List<Fruit>();
        [DataMember] public Dictionary<Cell, Tint> Imprints = new Dictionary<Cell, Tint>();
        [DataMember(EmitDefaultValue = false)] public int WidgetSquare;
        [DataMember(EmitDefaultValue = false)] public bool WidgetFullScreen;
        [DataMember(EmitDefaultValue = false)] public Cell? WidgetAnchor;
        [DataMember(EmitDefaultValue = false)] public long NextLayerOrder;
        [DataMember(EmitDefaultValue = false)] public double GeneEditStep;
        [DataMember(EmitDefaultValue = false)] public Dictionary<Cell, SquareUse> SquareUses;
        [DataMember(EmitDefaultValue = false)] public Dictionary<long, Egg> Eggs;
        [DataMember(EmitDefaultValue = false)] public bool ShowActive;
        [DataMember(EmitDefaultValue = false)] public bool ShowComplete;
        [DataMember(EmitDefaultValue = false)] public long ShowMoves;
        [DataMember(EmitDefaultValue = false)] public int ShowCastSize;
        [DataMember(EmitDefaultValue = false)] public long ShowGoal;
        [DataMember(EmitDefaultValue = false)] public uint ShowSeed;
        [DataMember(EmitDefaultValue = false)] public double ShowSeconds;
        [DataMember(EmitDefaultValue = false)] public bool ShowNoRespawn;
        [DataMember(EmitDefaultValue = false)] public bool ShowUntilExtinction;
        [DataMember(EmitDefaultValue = false)] public long ShowLogOffset = 0;
        [DataMember(EmitDefaultValue = false)] public BrowserBerryOptions BrowserBerryRules = null;
        [DataMember(EmitDefaultValue = false)] public bool ArenaCleared;
        [DataMember(EmitDefaultValue = false)] public bool FallingDamage;
        [DataMember(EmitDefaultValue = false)] public bool FlashFallLanding;
        [DataMember(EmitDefaultValue = false)] public bool VineRegeneration;
        [DataMember(EmitDefaultValue = false)] public bool IgnoreFullMoonIncubation = false;
        [DataMember(EmitDefaultValue = false)] public double? VineShrinkRate = null;
        [DataMember(EmitDefaultValue = false)] public FallFlash FallLandingFlash;
        [DataMember(EmitDefaultValue = false)] public string SourceRunFolder = null;
        [DataMember(EmitDefaultValue = false)] public long? SourceRunTick = null;
        [DataMember(EmitDefaultValue = false)] public List<long> ShowFounders;

        private ColorGrid previousDesktop;
        private DateTimeOffset? eggClock;
        private double? eggLatitude, eggLongitude;
        private double fruitMoonLift;
        internal bool VineContactsChecked = true;
        public ColorField Field { get; private set; }
        internal ManualSteering Manual { get; set; }
        internal Snake ManualSnake
        {
            get
            {
                if (Manual == null) return null;
                return Snakes.Find(snake => Manual.SnakeId.HasValue ? snake.Id == Manual.SnakeId : snake.IsResident);
            }
        }

        private World(int width, int height)
        {
            Width = width;
            Height = height;
        }

        public World(int width, int height, uint seed, IDictionary<Gene, double> firstBirth, int widgetSquare = 0)
            : this(width, height)
        {
            var random = new SaverRandom(seed);
            WidgetSquare = widgetSquare;
            ShowSeed = seed;
            AddResident(Genome.Roll(random, firstBirth), Rgb.StartingGreen, random);
            RandomState = random.State;
        }

        internal static World BeginSurvivalReplay(ColorGrid habitat, Genome genes, Rgb skin, uint seed,
            double night, int? birthLength = null)
        {
            var world = new World(habitat.Width, habitat.Height);
            var random = new SaverRandom(seed);
            if (birthLength.HasValue)
                random.Next(); // Keep the continuation aligned when the birth draw is forced.
            Snake resident = world.AddResident(genes, skin, random, birthLength);
            resident.Stress = 0.75 * resident.Capacity(night);
            world.RandomState = random.State;
            return world;
        }

        public long NewId() { return NextId++; }

        public bool Contains(Cell point) { return point.X >= 0 && point.X < Width && point.Y >= 0 && point.Y < Height; }

        internal Cell MoveDestination(Cell point, int heading)
        {
            Cell next = point.Move(Cell.Directions[heading]);
            if (BrowserBerryRules == null || BrowserBerryRules.Walls || !Contains(point) || Contains(next)) return next;
            int x = next.X < 0 ? Width - 1 : next.X >= Width ? 0 : next.X;
            int y = next.Y < 0 ? Height - 1 : next.Y >= Height ? 0 : next.Y;
            return new Cell(x, y);
        }

        internal int BoardDistance(Cell first, Cell second)
        {
            if (BrowserBerryRules == null || BrowserBerryRules.Walls || !Contains(first) || !Contains(second))
                return FoodDistance(first, second);
            int dx = Math.Abs(first.X - second.X), dy = Math.Abs(first.Y - second.Y);
            return Math.Min(dx, Width - dx) + Math.Min(dy, Height - dy);
        }

        public void Step(ColorGrid desktop, double night, DateTimeOffset? now = null,
            double? latitude = null, double? longitude = null)
        {
            eggClock = now;
            eggLatitude = latitude;
            eggLongitude = longitude;
            fruitMoonLift = now.HasValue ? Daylight.FruitMoonLift(now.Value, latitude, longitude) : 0;
            Advance(desktop, night, StepSeconds, true);
        }

        internal void AwardFruitGrowth(Snake snake)
        {
            double value = snake.Express(Gene.FruitGrowthOpacity, 0) + fruitMoonLift;
            if (value > 0) snake.QueueFruitGrowth(value);
        }

        internal void ReplayStep(ColorGrid desktop, double night, double seconds)
        {
            // Score how long the founder survives without starting a new vine merge inside the replay.
            Advance(desktop, night, seconds, false);
        }

        private void Advance(ColorGrid desktop, double night, double seconds, bool decompose)
        {
            Resize(desktop.Width, desktop.Height);
            FadeImprints(seconds);
            SampleField(desktop, night);
            var random = new SaverRandom(RandomState);
            World habitat = decompose ? this : null;
            if (habitat != null) EnsureLayers();
            FallLandingFlash = null;

            Snake[] active = Snakes.ToArray();
            foreach (Snake mother in active)
                if (mother.MaternalStabilityTicks > 0) mother.MaternalStabilityTicks--;
            CollectReadyEggs(random);
            Snake selected = ManualSnake;
            foreach (Snake snake in active)
            {
                if (snake.AgentToken != null) continue;
                UpdateFamily(snake);
                ManualSteering steering = snake == selected ? Manual : null;
                long moves = snake.Moves;
                snake.Advance(Field, night, seconds, random,
                    point => Stamp(snake, point, night, random),
                    point => Arrive(snake, point, night, random), habitat, steering);
                if (ShowActive) ShowMoves += snake.Moves - moves;
                if (steering == null || !steering.Paused) LayEgg(snake, random);

                if (snake.Body.Count == 0)
                {
                    Cell death = snake.RecentPath[snake.RecentPath.Count - 1];
                    if (decompose && Contains(death))
                        Ecology.Decompose(this, snake, death, night);
                    Snakes.Remove(snake);
                    if (decompose && snake.IsResident && !ShowNoRespawn)
                    {
                        AddResident(Genome.Roll(random, null), Rgb.StartingGreen, random);
                    }
                }
                else if (!snake.IsResident && !snake.Entering && !snake.VisibleOn(Field))
                    Snakes.Remove(snake);
            }
            if (selected != null && !Snakes.Contains(selected)) Manual = null;
            foreach (Snake snake in Snakes) UpdateFamily(snake);

            if (decompose)
                Ecology.Advance(this, seconds, night, random);
            TryVisitor(random, night, seconds);
            RandomState = random.State;
            Ticks++;
            if (FallLandingFlash != null) FallLandingFlash.Tick = Ticks;
            CheckShowComplete();
        }

        internal void MoveAgent(Snake snake, int heading, bool bypass, double night)
        {
            EnsureLayers();
            UpdateFamily(snake);
            var random = new SaverRandom(RandomState);
            var control = new ManualSteering { Heading = heading, Paused = false, Boost = bypass, SingleMove = true };
            long moves = snake.Moves;
            snake.Advance(Field, night, StepSeconds, random,
                point => Stamp(snake, point, night, random),
                point => Arrive(snake, point, night, random), this, control);
            if (ShowActive) ShowMoves += snake.Moves - moves;
            LayEgg(snake, random);
            RandomState = random.State;
            if (snake.Body.Count == 0)
            {
                Cell death = snake.RecentPath[snake.RecentPath.Count - 1];
                if (Contains(death)) Ecology.Decompose(this, snake, death, night);
                Snakes.Remove(snake);
            }
            else if (!snake.Entering && !snake.VisibleOn(Field)) Snakes.Remove(snake);
            foreach (Snake other in Snakes) UpdateFamily(other);
            CheckShowComplete();
        }

        private void CheckShowComplete()
        {
            if (!ShowActive) return;
            if ((ShowNoRespawn && IsExtinct) || (!ShowUntilExtinction && ShowMoves >= ShowGoal))
                ShowComplete = true;
        }

        internal bool IsExtinct
        {
            get { return Snakes.Count == 0 && (Eggs == null || !Eggs.Values.Any(egg => Contains(egg.Position))); }
        }

        internal void StartShow(int cast, bool noRespawn = false, bool randomSpawn = false, bool untilExtinction = false)
        {
            if (WidgetSquare == 0)
                throw new InvalidOperationException("The endurance show needs the widget habitat.");
            if (cast < 1 || cast > ShowTarget)
                throw new ArgumentOutOfRangeException("cast");
            if (randomSpawn && cast > Width * Height)
                throw new ArgumentOutOfRangeException("cast", "Random spawn cast exceeds arena cell count.");
            if (Snakes.Count != 1 || Vines.Count != 0 || Fruits.Count != 0)
                throw new InvalidOperationException("The endurance show starts from a fresh world.");

            ShowActive = true;
            ShowComplete = false;
            ShowUntilExtinction = untilExtinction;
            ShowNoRespawn = noRespawn || untilExtinction;
            ShowMoves = 0;
            ShowCastSize = cast;
            ShowGoal = ShowTarget;
#if ZNAKE_SMOKE
            long goal;
            if (Int64.TryParse(Environment.GetEnvironmentVariable("ZNAKE_SHOW_TARGET"), out goal) && goal > 0)
                ShowGoal = goal;
#endif
            if (untilExtinction) ShowGoal = 0;
            var random = new SaverRandom(RandomState);
            if (randomSpawn)
            {
                var occupiedHeads = new HashSet<Cell>();
                var occupiedCells = new HashSet<Cell>();
                PlaceInArena(Snakes[0], random, occupiedHeads, occupiedCells);
                while (Snakes.Count < cast)
                    AddRandomInArenaSnake(random, occupiedHeads, occupiedCells);
            }
            else
            {
                var used = new HashSet<int>();
                int slot = EntrySlotOf(Snakes[0]);
                if (slot >= 0) used.Add(slot);
                while (Snakes.Count < cast) AddOpeningSnake(random, used);
            }
            ShowFounders = Snakes.Select(snake => snake.Id).ToList();
            RandomState = random.State;
        }

        private void PlaceInArena(Snake snake, SaverRandom random, HashSet<Cell> occupiedHeads, HashSet<Cell> occupiedCells)
        {
            int length = snake.Body != null && snake.Body.Count > 0 ? snake.Body.Count : snake.Genes.BirthLength(random);
            int heading;
            Cell head = PickFreeCell(random, occupiedHeads);
            List<Cell> body = BuildInArenaBody(head, length, random, occupiedCells, out heading);
            snake.Body = body;
            snake.SegmentOpacities = null;
            snake.SplitTailPass = false;
            snake.Heading = heading;
            snake.Entering = false;
            snake.Speed = 1;
            snake.LargestLength = Math.Max(snake.LargestLength, body.Count);
            snake.RecentPath = new List<Cell>(body);
            snake.RecentPath.Reverse();
            if (NextLayerOrder > 0) PlaceInitialLayers(snake);
            occupiedHeads.Add(head);
            foreach (Cell cell in body) occupiedCells.Add(cell);
        }

        private Snake AddRandomInArenaSnake(SaverRandom random, HashSet<Cell> occupiedHeads, HashSet<Cell> occupiedCells)
        {
            Genome genes = Genome.Roll(random, null);
            Rgb skin = Rgb.Mix(Rgb.StartingGreen, new Rgb(random.Next(), random.Next(), random.Next()), 0.55);
            int length = genes.BirthLength(random);
            int heading;
            Cell head = PickFreeCell(random, occupiedHeads);
            List<Cell> body = BuildInArenaBody(head, length, random, occupiedCells, out heading);
            var snake = new Snake(NewId(), false, genes, skin, body, heading)
            {
                Entering = false,
                StaysInArena = true,
                Speed = 1
            };
            snake.RollColorMutation(random);
            if (NextLayerOrder > 0) PlaceInitialLayers(snake);
            Snakes.Add(snake);
            occupiedHeads.Add(head);
            foreach (Cell cell in body) occupiedCells.Add(cell);
            return snake;
        }

        private Cell PickFreeCell(SaverRandom random, HashSet<Cell> occupiedHeads)
        {
            int total = Width * Height;
            if (occupiedHeads.Count >= total)
                throw new InvalidOperationException("No free arena cells remain for spawn.");
            int start = random.Index(total);
            for (int offset = 0; offset < total; offset++)
            {
                int index = (start + offset) % total;
                var candidate = new Cell(index % Width, index / Width);
                if (!occupiedHeads.Contains(candidate)) return candidate;
            }
            throw new InvalidOperationException("No free arena cells remain for spawn.");
        }

        private List<Cell> BuildInArenaBody(Cell head, int length, SaverRandom random, HashSet<Cell> occupiedCells, out int heading)
        {
            var body = new List<Cell>(length) { head };
            int preferredHeading = random.Index(Cell.Directions.Length);
            heading = preferredHeading;

            while (body.Count < length)
            {
                Cell current = body[body.Count - 1];
                Cell? chosen = null;
                int startDir = random.Index(Cell.Directions.Length);
                for (int pass = 0; pass < 3 && !chosen.HasValue; pass++)
                {
                    for (int step = 0; step < Cell.Directions.Length; step++)
                    {
                        int dir = (startDir + step) % Cell.Directions.Length;
                        Cell next = current.Move(Cell.Directions[dir]);
                        if (!Contains(next)) continue;
                        if (pass == 0 && (occupiedCells.Contains(next) || body.Contains(next))) continue;
                        if (pass == 1 && body.Contains(next)) continue;
                        chosen = next;
                        break;
                    }
                }
                body.Add(chosen ?? current);
            }

            if (body.Count >= 2)
            {
                var dx = body[0].X - body[1].X;
                var dy = body[0].Y - body[1].Y;
                for (int d = 0; d < Cell.Directions.Length; d++)
                {
                    if (Cell.Directions[d].X == dx && Cell.Directions[d].Y == dy)
                    {
                        heading = d;
                        break;
                    }
                }
            }
            return body;
        }

        internal int EntrySlotOf(Snake snake)
        {
            if (!snake.Entering || snake.Body.Count == 0) return -1;
            Cell head = snake.Body[0];
            if (head.X < 0) return EntrySlot(0, head.Y);
            if (head.Y < 0) return EntrySlot(1, head.X);
            if (head.X >= Width) return EntrySlot(2, head.Y);
            if (head.Y >= Height) return EntrySlot(3, head.X);
            return -1;
        }

        private int EntrySlot(int heading, int along)
        {
            return heading * Math.Max(Width, Height) + along;
        }

        private Snake AddOpeningSnake(SaverRandom random, HashSet<int> used)
        {
            Genome genes = Genome.Roll(random, null);
            Rgb skin = Rgb.Mix(Rgb.StartingGreen, new Rgb(random.Next(), random.Next(), random.Next()), 0.55);
            for (int attempt = 0; attempt < 256; attempt++)
            {
                int heading = random.Index(Cell.Directions.Length);
                int along = random.Index(heading % 2 == 0 ? Height : Width);
                if (!used.Add(EntrySlot(heading, along))) continue;
                Snake snake = AddEnteringSnake(random, false, genes, skin, null, heading, along);
                snake.StaysInArena = true;
                return snake;
            }
            throw new InvalidOperationException("The show cannot find another distinct entry position.");
        }

        private void Arrive(Snake snake, Cell point, double night, SaverRandom random)
        {
            Ecology.Eat(this, snake, point, night);
            Egg egg;
            if (Eggs != null && Eggs.TryGetValue(snake.Id, out egg) && EggReady(egg) && point.Equals(egg.Position))
                Hatch(snake.Id, egg, snake, random);
        }

        internal bool BiteTail(double night, bool browserSkin)
        {
            Snake parent = ManualSnake;
            if (WidgetSquare == 0 || parent == null || parent.Body.Count < 2)
                return false;
            Cell target = MoveDestination(parent.Body[0], parent.ManualHeading(Manual));
            if (!Contains(target)) return false;
            int cut = parent.Body.FindLastIndex(point => point.Equals(target));
            if (cut < 1) return false;
            if (cut == parent.Body.Count - 1)
            {
                parent.EatTail(night);
                Manual.TailPass = null;
                Manual.TailPassClone = null;
            }
            else
            {
                Manual.TailPassClone = SplitTail(parent, cut, night, browserSkin);
                Manual.TailPass = target;
            }
            Manual.Boost = false;
            Manual.Paused = false;
            return true;
        }

        private Snake SplitTail(Snake parent, int cut, double night, bool browserSkin)
        {
            int remaining = cut + 1;
            var oldFraction = parent.TailUnits;
            const double half = 0.5;
            List<Cell> detached = parent.Body.GetRange(cut, parent.Body.Count - cut);
            detached.Reverse();
            parent.Body.RemoveRange(remaining, parent.Body.Count - remaining);
            if (parent.LayerOrder != null)
                parent.LayerOrder.RemoveRange(remaining, parent.LayerOrder.Count - remaining);
            parent.SetTailFraction(half);
            parent.SplitTailPass = true;

            int limit = remaining - 1;
            bool multiple = detached.Count > limit;
            var random = new SaverRandom(RandomState);
            Snake clone = null;
            for (int start = 0; start < detached.Count; start += limit)
            {
                List<Cell> body = detached.GetRange(start, Math.Min(limit, detached.Count - start));
                Cell from = start + 1 < detached.Count ? detached[start + 1] : detached[start];
                Cell to = start + 1 < detached.Count ? detached[start] : detached[start - 1];
                Cell towardHead = new Cell(to.X - from.X, to.Y - from.Y);
                int heading = Array.IndexOf(Cell.Directions, towardHead);
                Genome genes = parent.Genes.Copy();
                if (multiple) genes.MutateSplit(random, night);
                clone = new Snake(NewId(), false, genes, parent.Skin, body, heading < 0 ? parent.Heading : heading)
                {
                    BirthColor = parent.BirthColor,
                    MutatedChannels = parent.MutatedChannels,
                    Speed = parent.Speed,
                    StaysInArena = parent.StaysInArena,
                    DependentParentId = BrowserBerryRules == null ? null : (long?)parent.Id
                };
                // Reversed tip deficit is placed at the clone's tail; shared cut cell contributes half to each side.
                bool atCut = start + body.Count == detached.Count;
                if (start == 0) clone.SetTailUnits(oldFraction);
                if (atCut) clone.ShrinkTail(half);
                if (atCut && clone.Body.Count > 0 && clone.Body[clone.Body.Count-1].Equals(parent.Body[parent.Body.Count-1])) clone.SplitTailPass = true;
                if (NextLayerOrder > 0) PlaceInitialLayers(clone);
                Snakes.Add(clone);
            }
            RandomState = random.State;
            return clone;
        }

        private void LayEgg(Snake snake, SaverRandom random)
        {
            if (!eggClock.HasValue || snake.Body.Count == 0) return;
            int fullLength = snake.Body.Count - (snake.TailUnits < LengthArithmetic.One ? 1 : 0);
            if (snake.LaidEggAtLength && fullLength < (snake.EggLayingThreshold == 0 ? 21 : snake.EggLayingThreshold))
            {
                snake.LaidEggAtLength = false;
                snake.EggLayingThreshold = 0;
            }
            if (fullLength < 5 || snake.LaidEggAtLength || snake.MaternalStable || snake.Entering || snake.Exiting || HasEgg(snake.Id))
                return;
            if (snake.EggLayingThreshold == 0)
            {
                double fertility = snake.Express(Gene.Fertility, 0);
                // Neutral legacy genomes do not need a threshold draw.
                if (fertility != 0) snake.ActivateGene(Gene.Fertility);
                snake.EggLayingThreshold = fertility == 0 ? 21 : Reproduction.Threshold(fertility, random.Next());
            }
            if (fullLength < snake.EggLayingThreshold) return;
            Cell nest = snake.Body[snake.Body.Count - 1];
            if (!Contains(nest) || (Eggs != null && Eggs.Values.Any(egg => egg.Position.Equals(nest))))
                return;
            if (Eggs == null) Eggs = new Dictionary<long, Egg>();
            int litter = Reproduction.Litter(fullLength, random.Next());
            int contribution = Reproduction.Contribution(fullLength);
            var clutch = new Egg
            {
                LitterSize = litter,
                ContributionSquares = contribution,
                LayingSkin = snake.Skin,
                Position = nest,
                DueUtcTicks = (IgnoreFullMoonIncubation ? eggClock.Value :
                    Daylight.NextWidgetFullMoon(eggClock.Value, eggLatitude, eggLongitude)).UtcDateTime.Ticks,
                Parent = SpeciesTemplate.FromSnake(snake)
            };
            // Transfer exact physical mass into the clutch now, so orphan hatching cannot
            // duplicate or lose the mother's reserved investment during incubation.
            snake.ShrinkTailUnits(clutch.BabyUnits * litter);
            Eggs.Add(snake.Id, clutch);
            snake.LaidEggAtLength = true;
        }

        internal bool HasEgg(long parent) { return Eggs != null && Eggs.ContainsKey(parent); }

        private bool EggReady(Egg egg)
        {
            return eggClock.HasValue && (IgnoreFullMoonIncubation ||
                eggClock.Value.UtcDateTime.Ticks >= egg.DueUtcTicks) && Contains(egg.Position);
        }

        internal int? NestHeading(Snake parent)
        {
            Egg egg;
            return Eggs != null && Eggs.TryGetValue(parent.Id, out egg) && EggReady(egg)
                ? egg.ReturnHeading(this, parent.Body[0], parent.Heading) : null;
        }

        private void CollectReadyEggs(SaverRandom random)
        {
            if (Eggs == null || Eggs.Count == 0) return;
            foreach (var entry in Eggs.Where(item => EggReady(item.Value)).ToArray())
            {
                Egg egg = entry.Value;
                Snake parent = Snakes.Find(snake => snake.Id == entry.Key);
                if (parent == null || parent.Body[0].Equals(egg.Position))
                    Hatch(entry.Key, egg, parent, random);
            }
        }

        private void Hatch(long parentId, Egg egg, Snake parent, SaverRandom random)
        {
            int count = egg.LitterSize == 0 ? 1 : egg.LitterSize;
            BigInteger tail;
            BigInteger whole = BigInteger.DivRem(egg.BabyUnits, LengthArithmetic.One, out tail);
            int cells = checked((int)whole + (tail.IsZero ? 0 : 1));
            var bodies = HatchBodies(egg.Position, count, cells, random);
            Rgb birthSkin = parent == null ? egg.LayingSkin.GetValueOrDefault(egg.Parent.BirthColor) : parent.Skin;
            ColorChannels channels = parent == null ? egg.Parent.Channels : parent.Sensitivity;
            if (parent != null) parent.MaternalStabilityTicks = 84 + random.Index(11);
            EnsureLayers();
            foreach (List<Cell> body in bodies)
            {
                int heading = parent == null ? 0 : parent.Heading;
                if (body.Count > 1)
                {
                    int d = Array.IndexOf(Cell.Directions, new Cell(body[0].X-body[1].X, body[0].Y-body[1].Y));
                    if (d >= 0) heading = d;
                }
                var baby = new Snake(NewId(), false, egg.Parent.Genes.Copy(), birthSkin, body, heading)
                    { MutatedChannels = channels };
                if (!tail.IsZero) baby.SetTailUnits(tail);
                if (BrowserBerryRules != null)
                {
                    if (parent != null) baby.DependentParentId = parent.Id;
                    BrowserBerryAi.MutateHatchlingGenes(baby.Genes, random);
                }
                if (egg.LitterSize != 0 && random.Next() < 0.35)
                    baby.Genes[Gene.Fertility] = Numbers.Finite(baby.Genes[Gene.Fertility] + random.Between(-0.10, 0.10));
                baby.StaysInArena = ShowActive || (parent != null && parent.StaysInArena);
                PlaceInitialLayers(baby);
                Snakes.Add(baby);
            }
            Eggs.Remove(parentId);
        }

        // The normal case is a contiguous serpentine path starting at the nest.
        // Each sibling receives its own nonoverlapping run of cells. If a board
        // is too small for the entire clutch, use the existing layered spawn rules.
        private List<List<Cell>> HatchBodies(Cell nest, int count, int cells, SaverRandom random)
        {
            var result = new List<List<Cell>>();
            long area = (long)Width * Height;
            long total = (long)count * cells;
            long index = (long)nest.Y * Width + (nest.Y % 2 == 0 ? nest.X : Width - 1 - nest.X);
            if (total <= area)
            {
                int dir = index + total <= area ? 1 : -1;
                if (dir < 0 && index - total + 1 < 0)
                {
                    dir = 1;
                    index = Math.Min(index, area-total);
                }
                for (int baby = 0; baby < count; baby++)
                {
                    var body = new List<Cell>(cells);
                    for (int i = 0; i < cells; i++, index += dir)
                    {
                        int y = (int)(index / Width), x = (int)(index % Width);
                        body.Add(new Cell(y % 2 == 0 ? x : Width-1-x, y));
                    }
                    result.Add(body);
                }
                return result;
            }
            var heads = new HashSet<Cell>();
            var occupied = new HashSet<Cell>();
            for (int baby = 0; baby < count; baby++)
            {
                Cell head = baby == 0 || heads.Count >= area ? nest : PickFreeCell(random, heads);
                int unused;
                List<Cell> body = cells == 1 ? new List<Cell> { head } : BuildInArenaBody(head, cells, random, occupied, out unused);
                heads.Add(head);
                foreach (Cell point in body) occupied.Add(point);
                result.Add(body);
            }
            return result;
        }

        internal Snake DependentParent(Snake child)
        {
            if (BrowserBerryRules == null || !child.DependentParentId.HasValue) return null;
            Snake parent = Snakes.Find(snake => snake.Id == child.DependentParentId.Value);
            return parent != null && parent.Body.Count > 0 &&
                (BrowserBerryRules.LifelongBond || child.Body.Count <= parent.Body.Count) ? parent : null;
        }

        private void UpdateFamily(Snake child)
        {
            if (BrowserBerryRules == null || !child.DependentParentId.HasValue) return;
            Snake parent = DependentParent(child);
            if (parent == null)
            {
                child.DependentParentId = null;
                child.ReachedParent = false;
            }
            else if (!child.ReachedParent)
                child.ReachedParent = BoardDistance(child.Body[0], parent.Body[0]) <= BrowserBerryAi.AdventureRadius(child);
        }

        internal double? BabyForagingRadius(Snake child)
        {
            if (DependentParent(child) == null) return null;
            double radius = BrowserBerryAi.AdventureRadius(child);
            return child.ReachedParent ? radius : Math.Min(1.5, radius);
        }

        internal bool ProtectsBodyContact(Snake first, Snake parent, Snake second)
        {
            if (parent == second) return true;
            Snake otherParent = DependentParent(second);
            return otherParent == first || (parent != null && otherParent == parent);
        }

        internal void SampleField(ColorGrid desktop, double night)
        {
            if (!VineContactsChecked) Ecology.MergeTouchingVines(this, night);
            Field = new ColorField(desktop, previousDesktop, Imprints);
            Ecology.TintField(this, Field, night);
            previousDesktop = desktop;
        }

        internal double SquareStrength(IList<Cell> body)
        {
            if (SquareUses == null || SquareUses.Count == 0) return 1;
            double total = 0;
            int count = 0;
            foreach (Cell cell in body)
            {
                if (!Contains(cell)) continue;
                total += SquareStrengthAt(cell);
                count++;
            }
            return count == 0 ? 0 : total / count;
        }

        internal double SquareStrengthAt(Cell cell)
        {
            SquareUse use;
            return SquareUses != null && SquareUses.TryGetValue(cell, out use) ? use.Strength(Ticks) : 1;
        }

        internal void ConsumeSquares(IList<Cell> body, double recovery)
        {
            if (SquareUses == null) SquareUses = new Dictionary<Cell, SquareUse>();
            foreach (Cell cell in body.Distinct())
            {
                if (!Contains(cell)) continue;
                SquareUse use;
                SquareUses.TryGetValue(cell, out use);
                SquareUses[cell] = use.Consume(Ticks, recovery);
            }
        }

        internal bool TryReframe(int width, int height, Cell shift)
        {
            if (width == 1 && height == 1) return false;
            if (width == Width && height == Height && shift.X == 0 && shift.Y == 0) return true;

            Func<Cell, bool> fits = point => point.X >= 0 && point.X < width && point.Y >= 0 && point.Y < height;
            if (Snakes.Any(snake => snake.Body.Any(point => Contains(point) && !fits(point.Move(shift)))))
                return false;
            if (Eggs != null && Eggs.Values.Any(egg => Contains(egg.Position) && !fits(egg.Position.Move(shift))))
                return false;

            Width = width;
            Height = height;
            previousDesktop = null;
            Field = null;
            foreach (Snake snake in Snakes)
            {
                for (int index = 0; index < snake.Body.Count; index++)
                    snake.Body[index] = snake.Body[index].Move(shift);
                for (int index = 0; index < snake.RecentPath.Count; index++)
                    snake.RecentPath[index] = snake.RecentPath[index].Move(shift);
            }
            foreach (Vine vine in Vines)
            {
                foreach (VineSquare square in vine.Squares)
                    square.Position = square.Position.Move(shift);
                if (vine.LastSquare1.HasValue) vine.LastSquare1 = vine.LastSquare1.Value.Move(shift);
                if (vine.LastSquare2.HasValue) vine.LastSquare2 = vine.LastSquare2.Value.Move(shift);
                vine.Squares.RemoveAll(square => !Contains(square.Position));
                if (WidgetSquare != 0 && !Ecology.IsActive(vine)) vine.Inactive = true;
            }
            foreach (Fruit fruit in Fruits)
                fruit.Position = fruit.Position.Move(shift);
            Fruits.RemoveAll(fruit => !Contains(fruit.Position));
            if (Eggs != null)
                foreach (Egg egg in Eggs.Values) egg.Position = egg.Position.Move(shift);
            if (FallLandingFlash != null)
                ReframeFallFlash(point => point.Move(shift));
            if (Manual != null && Manual.TailPass.HasValue)
                Manual.TailPass = Manual.TailPass.Value.Move(shift);
            Imprints = Imprints.Where(entry => Contains(entry.Key.Move(shift)))
                .ToDictionary(entry => entry.Key.Move(shift), entry => entry.Value);
            if (SquareUses != null)
                SquareUses = SquareUses.Where(entry => Contains(entry.Key.Move(shift)))
                    .ToDictionary(entry => entry.Key.Move(shift), entry => entry.Value);
            return true;
        }

        public void FadeImprints(double seconds)
        {
            if (seconds <= 0 || Imprints.Count == 0) return;
            double fade = Math.Pow(0.5, seconds / ImprintHalfLife);
            foreach (Cell point in Imprints.Keys.ToArray())
            {
                Tint fading = Imprints[point];
                fading.Alpha *= fade;
                if (fading.Alpha < 0.001)
                    Imprints.Remove(point);
                else
                    Imprints[point] = fading;
            }
        }

        internal void Stamp(Snake snake, Cell point, double night, SaverRandom random)
        {
            if (!Contains(point) || random.Next() >= 0.09 * snake.Express(Gene.Imprint, night))
                return;
            Tint existing;
            Imprints.TryGetValue(point, out existing);
            double weight = snake.ImprintWeight(night);
            Rgb tone = snake.Skin;
            if (WidgetSquare != 0)
            {
                Rgb background = Field.At(point);
                int roll = random.Index(111);
                int channels = roll < 100 ? 1 : roll < 110 ? 2 : 3;
                int first = random.Index(3);
                double step = 1 / (255 * weight);
                tone = new Rgb(
                    MarkChannel(background.R, tone.R, step, (3 - first) % 3 < channels),
                    MarkChannel(background.G, tone.G, step, (4 - first) % 3 < channels),
                    MarkChannel(background.B, tone.B, step, (5 - first) % 3 < channels));
                if (tone.R == background.R && tone.G == background.G && tone.B == background.B) return;
            }
            snake.ActivateGene(Gene.Imprint);
            Imprints[point] = new Tint(tone, weight).Over(existing);
        }

        private static double MarkChannel(double background, double skin, double step, bool selected)
        {
            return selected ? Numbers.Unit(background + Math.Sign(skin - background) * step) : background;
        }

        public bool IsOccupied(Cell point)
        {
            foreach (Snake other in Snakes)
                if (other.Body.Contains(point)) return true;
            return false;
        }

        internal long NewLayerOrder()
        {
            if (NextLayerOrder == 0) NextLayerOrder = 1;
            return NextLayerOrder++;
        }

        internal void EnsureLayers()
        {
            if (NextLayerOrder > 0) return;
            NextLayerOrder = 1;
            foreach (Snake snake in Snakes) PlaceInitialLayers(snake);
        }

        internal void PlaceInitialLayers(Snake snake)
        {
            snake.LayerOrder = new List<long>(snake.Body.Count);
            for (int index = 0; index < snake.Body.Count; index++) snake.LayerOrder.Add(0);
            for (int index = snake.Body.Count - 1; index >= 0; index--)
                snake.LayerOrder[index] = NewLayerOrder();
        }

        private int SegmentCount(Cell position)
        {
            int count = 0;
            foreach (Snake other in Snakes)
                foreach (Cell segment in other.Body)
                    if (segment.Equals(position)) count++;
            return count;
        }

        internal int JumpHeight(Snake snake, Cell destination, int ignoredLayers = 0)
        {
            return ClimbHeight(snake, LandingLayer(destination, ignoredLayers));
        }

        internal int LandingLayer(Cell destination, int ignoredLayers = 0)
        {
            return Math.Max(0, SegmentCount(destination) - ignoredLayers);
        }

        internal int ClimbHeight(Snake snake, int landingLayer)
        {
            if (landingLayer == 0) return 0;
            int rise = landingLayer - HeadLayer(snake);
            return rise == 0 ? 1 : Math.Max(0, rise);
        }

        internal int HeadLayer(Snake snake)
        {
            Cell origin = snake.Body[0];
            if (snake.LayerOrder == null) return 0;
            long headOrder = snake.LayerOrder[0];
            int launchLayer = 0;
            foreach (Snake other in Snakes)
                for (int index = 0; index < other.Body.Count; index++)
                    if (other.LayerOrder != null && other.Body[index].Equals(origin) && other.LayerOrder[index] < headOrder)
                        launchLayer++;
            return launchLayer;
        }

        internal int FallHeading(Snake snake, SaverRandom random, out int drop)
        {
            drop = 0;
            Cell head = snake.Body[0];
            if (!Contains(head)) return -1;
            int launch = HeadLayer(snake);
            if (launch == 0) return -1;

            int first = -1, second = -1;
            int firstDrop = 0, secondDrop = 0;
            var seen = new HashSet<Cell>();
            for (int heading = 0; heading < Cell.Directions.Length; heading++)
            {
                Cell landing = MoveDestination(head, heading);
                if (!Contains(landing) || landing.Equals(head) || !seen.Add(landing)) continue;
                if (BrowserBerryRules != null && !BrowserBerryAi.CanMoveTo(this, snake, landing)) continue;
                int difference = launch - LandingLayer(landing);
                if (difference > firstDrop)
                {
                    second = first;
                    secondDrop = firstDrop;
                    first = heading;
                    firstDrop = difference;
                }
                else if (difference > secondDrop)
                {
                    second = heading;
                    secondDrop = difference;
                }
            }
            if (first < 0) return -1;
            double mean = second < 0 ? firstDrop : 0.5 * (firstDrop + secondDrop);
            double susceptibility = Numbers.Signed(snake.Express(Gene.FallSusceptibility, 0));
            if (susceptibility > -1) snake.ActivateGene(Gene.FallSusceptibility);
            double probability = FallProbability(mean * (1 + susceptibility));
            if (random.Next() >= probability) return -1;
            if (second >= 0 && random.Index(2) == 1)
            {
                drop = secondDrop;
                return second;
            }
            drop = firstDrop;
            return first;
        }

        internal static double FallProbability(double exponent)
        {
            return 1 - Math.Pow(0.9, exponent);
        }

        internal void RecordFall(Cell landing)
        {
            if (!FlashFallLanding) return;
            if (FallLandingFlash == null) FallLandingFlash = new FallFlash { Tick = Ticks };
            if (!FallLandingFlash.Landings.Contains(landing)) FallLandingFlash.Landings.Add(landing);
        }

        private void ReframeFallFlash(Func<Cell, Cell> map)
        {
            FallLandingFlash.Landings = FallLandingFlash.Landings.Select(map).Where(Contains).Distinct().ToList();
            if (FallLandingFlash.Landings.Count == 0) FallLandingFlash = null;
        }

        private Snake AddResident(Genome genes, Rgb skin, SaverRandom random, int? birthLength = null)
        {
            if (WidgetSquare != 0) return AddEnteringSnake(random, true, genes, skin, null);
            int length = Math.Min(Width * Height, birthLength ?? genes.BirthLength(random));
            var body = new List<Cell>(length);
            if (Width >= length)
            {
                int left = (Width - length) / 2;
                int row = Height / 2;
                for (int index = length - 1; index >= 0; index--)
                    body.Add(new Cell(left + index, row));
            }
            else
            {
                for (int index = length - 1; index >= 0; index--)
                {
                    int row = index / Width, column = index % Width;
                    body.Add(new Cell(row % 2 == 0 ? column : Width - 1 - column, row));
                }
            }
            var resident = new Snake(NewId(), true, genes, skin, body, 0);
            if (WidgetSquare != 0) resident.RollColorMutation(random);
            if (NextLayerOrder > 0) PlaceInitialLayers(resident);
            Snakes.Add(resident);
            return resident;
        }

        public static double VisitorRate(Snake resident, double night)
        {
            return resident.Express(Gene.VisitorArrival, night) * 0.0015;
        }

        internal void TryVisitor(SaverRandom random, double night, double seconds)
        {
            if (ShowUntilExtinction) return;
            Snake resident = Snakes.Find(snake => snake.IsResident);
            if (resident != null && random.Next() < 1 - Math.Exp(-seconds * VisitorRate(resident, night)))
                AddVisitor(random);
        }

        internal Snake Birth(SpeciesTemplate template, bool staysInArena = false)
        {
            var random = new SaverRandom(RandomState);
            Snake snake = AddVisitor(random, template);
            snake.StaysInArena = staysInArena;
            RandomState = random.State;
            return snake;
        }

        internal void RemoveAllSnakes()
        {
            Snakes.Clear();
            if (Eggs != null) Eggs.Clear();
            Manual = null;
            FallLandingFlash = null;
            ArenaCleared = true;
        }

        internal Snake AddVisitor(SaverRandom random, SpeciesTemplate template = null)
        {
            if (WidgetSquare != 0)
            {
                Genome inherited = template == null ? Genome.Roll(random, null) : template.Genes.Copy();
                Rgb color = template == null
                    ? Rgb.Mix(Rgb.StartingGreen, new Rgb(random.Next(), random.Next(), random.Next()), 0.55)
                    : template.BirthColor;
                return AddEnteringSnake(random, false, inherited, color, template == null ? null : (ColorChannels?)template.Channels);
            }
            int side = random.Index(4);
            int along = random.Index(side % 2 == 0 ? Height : Width);
            Cell head;
            switch (side)
            {
                case 0: head = new Cell(0, along); break;
                case 1: head = new Cell(along, 0); break;
                case 2: head = new Cell(Width - 1, along); break;
                default: head = new Cell(along, Height - 1); break;
            }

            Genome genes = template == null ? Genome.Roll(random, null) : template.Genes.Copy();
            int length = genes.BirthLength(random);
            Cell forward = Cell.Directions[side];
            var body = new List<Cell>(length);
            for (int index = 0; index < length; index++)
                body.Add(new Cell(head.X - forward.X * index, head.Y - forward.Y * index));
            Rgb skin = template == null ?
                Rgb.Mix(Rgb.StartingGreen, new Rgb(random.Next(), random.Next(), random.Next()), 0.55) :
                template.BirthColor;
            var visitor = new Snake(NewId(), false, genes, skin, body, side);
            if (template != null) visitor.MutatedChannels = template.Channels;
            else if (WidgetSquare != 0) visitor.RollColorMutation(random);
            if (NextLayerOrder > 0) PlaceInitialLayers(visitor);
            Snakes.Add(visitor);
            return visitor;
        }

        private Snake AddEnteringSnake(SaverRandom random, bool resident, Genome genes, Rgb skin,
            ColorChannels? channels, int heading = -1, int along = -1)
        {
            if (heading < 0) heading = random.Index(Cell.Directions.Length);
            if (along < 0) along = random.Index(heading % 2 == 0 ? Height : Width);
            Cell head = heading == 0 ? new Cell(-1, along) : heading == 1 ? new Cell(along, -1) :
                heading == 2 ? new Cell(Width, along) : new Cell(along, Height);
            Cell direction = Cell.Directions[heading];
            int length = genes.BirthLength(random);
            var body = new List<Cell>(length);
            for (int index = 0; index < length; index++)
                body.Add(new Cell(head.X - index * direction.X, head.Y - index * direction.Y));
            var snake = new Snake(NewId(), resident, genes, skin, body, heading)
            {
                Entering = true, Speed = 1, MutatedChannels = channels
            };
            if (!channels.HasValue) snake.RollColorMutation(random);
            if (NextLayerOrder > 0) PlaceInitialLayers(snake);
            Snakes.Add(snake);
            return snake;
        }

        internal Cell? FindVisibleFruit(Cell head, double radius, Snake observer, bool repel = false)
        {
            if (radius <= 0 || observer.Sensitivity == ColorChannels.None) return null;
            double nearest = Double.PositiveInfinity;
            Cell? result = null;
            foreach (Fruit fruit in Fruits)
            {
                Cell point = fruit.Position;
                int distance = FoodDistance(head, point);
                if (distance >= nearest || (radius < 100 && distance > radius)) continue;
                bool repellent = !observer.MatchesFruitColor(fruit.Tone);
                if (repellent != repel) continue;
                nearest = distance;
                result = point;
            }
            return result;
        }

        internal static int FoodDistance(Cell first, Cell second)
        {
            return Math.Abs(first.X - second.X) + Math.Abs(first.Y - second.Y);
        }

        private void Resize(int width, int height)
        {
            if (Width == width && Height == height) return;
            VineContactsChecked = false;
            int oldWidth = Width, oldHeight = Height;
            Width = width;
            Height = height;
            previousDesktop = null;
            foreach (Snake snake in Snakes)
            {
                Cell anchor = snake.IsResident ? snake.Body[0] : snake.Body.Find(point =>
                    point.X >= 0 && point.X < oldWidth && point.Y >= 0 && point.Y < oldHeight);
                Cell target = Map(anchor, oldWidth, oldHeight);
                int dx = target.X - anchor.X, dy = target.Y - anchor.Y;
                if (snake.IsResident)
                {
                    dx = FitShift(snake.Body.Min(point => point.X), snake.Body.Max(point => point.X), width, dx);
                    dy = FitShift(snake.Body.Min(point => point.Y), snake.Body.Max(point => point.Y), height, dy);
                }
                var shift = new Cell(dx, dy);
                for (int index = 0; index < snake.Body.Count; index++)
                {
                    Cell moved = snake.Body[index].Move(shift);
                    snake.Body[index] = snake.IsResident ? Clip(moved) : moved;
                }
                for (int index = 0; index < snake.RecentPath.Count; index++)
                    snake.RecentPath[index] = Clip(snake.RecentPath[index].Move(shift));
            }
            foreach (Vine vine in Vines)
            {
                foreach (VineSquare square in vine.Squares)
                    square.Position = Map(square.Position, oldWidth, oldHeight);
                if (vine.LastSquare1.HasValue) vine.LastSquare1 = Map(vine.LastSquare1.Value, oldWidth, oldHeight);
                if (vine.LastSquare2.HasValue) vine.LastSquare2 = Map(vine.LastSquare2.Value, oldWidth, oldHeight);
            }
            foreach (Fruit fruit in Fruits)
                fruit.Position = Map(fruit.Position, oldWidth, oldHeight);
            if (Eggs != null)
                foreach (Egg egg in Eggs.Values) egg.Position = Map(egg.Position, oldWidth, oldHeight);
            if (FallLandingFlash != null)
                ReframeFallFlash(point => Map(point, oldWidth, oldHeight));

            var resized = new Dictionary<Cell, Tint>();
            foreach (var imprint in Imprints)
            {
                Cell next = Map(imprint.Key, oldWidth, oldHeight);
                Tint prior;
                resized.TryGetValue(next, out prior);
                resized[next] = imprint.Value.Over(prior);
            }
            Imprints = resized;
            if (SquareUses != null)
                foreach (Cell cell in SquareUses.Keys.Where(cell => !Contains(cell)).ToArray()) SquareUses.Remove(cell);
        }

        private Cell Map(Cell point, int oldWidth, int oldHeight)
        {
            return Clip(new Cell((int)((long)point.X * Width / oldWidth),
                (int)((long)point.Y * Height / oldHeight)));
        }

        private static int FitShift(int min, int max, int size, int target)
        {
            return max - min < size ? Math.Max(-min, Math.Min(target, size - 1 - max)) : target;
        }

        private Cell Clip(Cell point)
        {
            return new Cell(Math.Max(0, Math.Min(Width - 1, point.X)),
                Math.Max(0, Math.Min(Height - 1, point.Y)));
        }
    }

    [DataContract]
    internal sealed class FallFlash
    {
        [DataMember(Name = "tick")] public long Tick;
        [DataMember(Name = "landings")] public List<Cell> Landings = new List<Cell>();
    }
}
