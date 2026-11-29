using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.Serialization;

namespace Znake
{
    internal enum Affect { Neutral, Calm, Stressed }

    internal sealed class ManualSteering
    {
        public long? SnakeId;
        public int Heading;
        public bool Paused = true;
        public bool Boost;
        public bool SingleMove;
        public Cell? TailPass;
        public Snake TailPassClone;
    }

    [DataContract]
    internal sealed class Snake
    {
        private ulong usedGenes, activeGenes, inhibitedGenes;
        private const double ResponseTolerance = 1e-9;
        internal const double IdleColorInterval = 2.33;
        internal const double ChronicStressLimit = 12;
        private const double ChronicStressStart = 2;
        private const long VisibleStressMiss = 5;

        [DataMember] public long Id;
        [DataMember] public bool IsResident;
        [DataMember] public Genome Genes;
        [DataMember] public double[] Learned = new double[(int)Gene.Count];

        [OnDeserialized]
        private void RestoreNewGenes(StreamingContext context)
        {
            if (Learned != null && Learned.Length >= (int)Gene.SelfFeeding && Learned.Length < (int)Gene.Count)
                Array.Resize(ref Learned, (int)Gene.Count);
            if (!BirthColor.HasValue) BirthColor = IsResident ? Rgb.StartingGreen : Skin;
        }
        [DataMember] public List<Cell> Body;
        [DataMember(EmitDefaultValue = false)] public List<long> LayerOrder;
        [DataMember(EmitDefaultValue = false)] public List<double?> SegmentOpacities;
        [DataMember(EmitDefaultValue = false)] public List<FruitGrowthAward> FruitGrowthAwards;
        [DataMember] public List<Cell> RecentPath;
        [DataMember] public int LargestLength;
        [DataMember] public int Heading;
        [DataMember] public Rgb Skin;
        [DataMember(EmitDefaultValue = false)] public Rgb? BirthColor;
        [DataMember(EmitDefaultValue = false)] public ColorChannels? MutatedChannels;
        [DataMember] public double Energy;
        [DataMember] public bool Saving;
        [DataMember] public int PendingGrowth;
        [DataMember] public double Stress;
        [DataMember(EmitDefaultValue = false)] public double? SmoothedStress;
        [DataMember] public double SaturatedFor;
        [DataMember] public double Assimilation;
        [DataMember] public Rgb StressColor;
        [DataMember] public bool HasStressColor;
        [DataMember] public double DifferentFor;
        [DataMember] public Rgb DriftColor;
        [DataMember] public double Speed;
        [DataMember] public double Motion;
        [DataMember] public double SprintRemaining;
        [DataMember] public bool Exiting;
        [DataMember(EmitDefaultValue = false)] public bool Entering;
        [DataMember(EmitDefaultValue = false)] public bool StaysInArena;
        [DataMember(EmitDefaultValue = false)] public bool LaidEggAtLength;
        [DataMember(EmitDefaultValue = false)] public long? DependentParentId;
        [DataMember(EmitDefaultValue = false)] public bool ReachedParent;
        [DataMember(EmitDefaultValue = false)] public double? SplitHeadOpacity;
        [DataMember(EmitDefaultValue = false)] public double? SplitTailOpacity;
        [DataMember(EmitDefaultValue = false)] public double? IdleColorSeconds;
        [DataMember(EmitDefaultValue = false)] public double? TailGrowthWait;
        [DataMember(EmitDefaultValue = false)] public long ConsecutiveMissedMoves;
        [DataMember(EmitDefaultValue = false)] public double HighStressSeconds;
        [DataMember(EmitDefaultValue = false)] public double RecentStressSpike;
        [DataMember(EmitDefaultValue = false)] public long? LastFruitTick;
        [DataMember(Name = "LastFruitWasAnti", EmitDefaultValue = false)] public bool LastFruitWasPoisonous;
        [DataMember(EmitDefaultValue = false)] public long Moves;
        [DataMember(EmitDefaultValue = false)] public string AgentToken;
        [DataMember(EmitDefaultValue = false)] public string LastAgentMove;
        [DataMember] public Affect Mood = Affect.Calm;
        [DataMember] public Gene LastMovingGene = Gene.Speed;

        public Snake(long id, bool resident, Genome genes, Rgb skin, List<Cell> body, int heading)
        {
            Id = id;
            IsResident = resident;
            Genes = genes;
            Skin = skin;
            BirthColor = skin;
            Body = body;
            Heading = heading;
            LargestLength = body.Count;
            RecentPath = new List<Cell>(body);
            RecentPath.Reverse();
        }

        internal ColorChannels Sensitivity
        {
            get { return MutatedChannels ?? ColorChannels.All; }
        }

        internal void RollColorMutation(SaverRandom random)
        {
            double roll = random.Next();
            if (roll < 0.000000001)
                MutatedChannels = ColorChannels.None;
            else if (roll < 0.000001001)
                MutatedChannels = (ColorChannels)(1 << random.Index(3));
            else if (roll < 0.001001001)
                MutatedChannels = ColorChannels.All ^ (ColorChannels)(1 << random.Index(3));
        }

        public double Express(Gene gene, double night)
        {
            usedGenes |= 1UL << (int)gene;
            double value = EffectiveGene(gene, night);
            if (HasNightBoost(gene))
            {
                usedGenes |= 1UL << (int)Gene.NightBoost;
                if (night > 0 && value > 0 && Genes[Gene.NightBoost] > 0)
                    ActivateGene(Gene.NightBoost);
            }
            return value;
        }

        internal double EffectiveGene(Gene gene, double night)
        {
            if (gene == Gene.VisionRadius) return Math.Max(0, Math.Min(100, Genes[gene]));
            return HasNightBoost(gene) ? Genes.Express(gene, Learned[(int)gene], night) : Genes[gene];
        }

        private static bool HasNightBoost(Gene gene)
        {
            return gene > Gene.Length13 && gene != Gene.LearningOffset && gene != Gene.NightBoost &&
                gene != Gene.VisionRadius && gene != Gene.MovementDrive &&
                gene != Gene.TailGrowthWindow && gene != Gene.MovementCostMultiplier &&
                gene != Gene.FoodSeeking && gene != Gene.Adventure &&
                gene != Gene.FruitGrowthOpacity && gene != Gene.FallSusceptibility;
        }

        internal double ManeuverUnitCost(double night, bool track = false)
        {
            double baseCost = track ? Express(Gene.ManeuverCost, night) : EffectiveGene(Gene.ManeuverCost, night);
            double multiplier = track ? Express(Gene.MovementCostMultiplier, night) : EffectiveGene(Gene.MovementCostMultiplier, night);
            double lengthFactor = Math.Pow(0.4, Math.Max(0, 5 - Body.Count));
            return Math.Min(Numbers.ArithmeticHeadroom, baseCost * lengthFactor * Math.Max(0, multiplier));
        }

        internal void ActivateGene(Gene gene) { activeGenes |= 1UL << (int)gene; }
        private void InhibitGene(Gene gene) { inhibitedGenes |= 1UL << (int)gene; }

        internal int GeneActivity(Gene gene)
        {
            ulong bit = 1UL << (int)gene;
            if ((activeGenes & bit) != 0) return 3;
            if ((inhibitedGenes & bit) != 0) return 2;
            return (usedGenes & bit) != 0 ? 1 : 0;
        }

        public double Capacity(double night, bool track = true)
        {
            return 0.8 + 0.8 * (track ? Express(Gene.StressCapacity, night) : EffectiveGene(Gene.StressCapacity, night));
        }

        public double TailDwell(double night, bool track = true)
        {
            return 1.25 + 9 * (track ? Express(Gene.TailDwell, night) : EffectiveGene(Gene.TailDwell, night));
        }
        public double SprintDuration(double night) { return 0.25 + 2.6 * Express(Gene.SprintDuration, night); }
        public double SprintCost(double night) { return 0.14 + 0.46 * Express(Gene.SprintCost, night); }
        public double SprintRate(double night)
        {
            return Express(Gene.Sprint, night) * (0.023 + 0.32 * Express(Gene.SprintFrequency, night));
        }

        public double TailOpacity(double night)
        {
            return 1 - 0.74 * Numbers.Unit(SaturatedFor / TailDwell(night, false));
        }

        internal double BrowserTailOpacity(double night)
        {
            return Math.Max(0.12, 1 - SaturatedFor / TailDwell(night, false));
        }

        internal double? SplitOpacity(int index)
        {
            if (index == 0 && SplitHeadOpacity.HasValue) return SplitHeadOpacity;
            return index == Body.Count - 1 ? SplitTailOpacity : null;
        }

        internal double? FruitOpacityAt(int index)
        {
            return SegmentOpacities == null ? null : SegmentOpacities[index];
        }

        internal double RenderOpacityAt(int index, double normalOpacity)
        {
            double? split = SplitOpacity(index);
            return split.HasValue ? split.Value * (FruitOpacityAt(index) ?? 1) : FruitOpacityAt(index) ?? normalOpacity;
        }

        internal void QueueFruitGrowth(double value)
        {
            if (FruitGrowthAwards == null) FruitGrowthAwards = new List<FruitGrowthAward>();
            FruitGrowthAwards.Add(new FruitGrowthAward(value));
            ActivateGene(Gene.FruitGrowthOpacity);
        }

        private void GrowFromFruit()
        {
            FruitGrowthAward award = FruitGrowthAwards[0];
            double opacity = award.TakeSquare();
            if (SegmentOpacities == null)
            {
                SegmentOpacities = new List<double?>(Body.Count);
                for (int index = 0; index < Body.Count - 1; index++) SegmentOpacities.Add(null);
            }
            SegmentOpacities.Add(opacity);
            if (!award.HasSquares)
            {
                FruitGrowthAwards.RemoveAt(0);
                if (FruitGrowthAwards.Count == 0) FruitGrowthAwards = null;
            }
        }

        internal void EatTail(double night)
        {
            DropTail();
            SaturatedFor = 0;
            Stress = Math.Max(0, Stress - TailStress(Gene.TailRelief, night));
        }

        private double TailStress(Gene gene, double night)
        {
            return (0.017 + 0.24 * Express(gene, night)) * (1 + 0.25 * Assimilation);
        }

        private bool CalmForTailGrowth(double night, double capacity)
        {
            return Stress <= capacity * Numbers.Unit(Express(Gene.TailGrowthWindow, night));
        }

        private void CheckTailGrowthBand(double night, double capacity)
        {
            if (TailGrowthWait.HasValue && !CalmForTailGrowth(night, capacity)) TailGrowthWait = null;
        }

        public double ImprintWeight(double night) { return Numbers.Unit(0.015 + 0.027 * Express(Gene.Imprint, night)); }

        internal bool MatchesFruitColor(Rgb tone)
        {
            return tone.SensitiveChannels(Skin, Sensitivity).HasSameBytes(Skin);
        }

        internal void SampleFruit(Rgb tone, bool poisonous, double night, bool homeAffinity)
        {
            Rgb sensed = poisonous ? tone.SensitiveChannels(Skin, Sensitivity) : Skin;
            LightResponse response = LightResponse.Sense(Skin, sensed);
            if (poisonous)
            {
                response.Feed = 0;
                response.Pressure = Math.Max(1.0 / 255, response.Pressure);
            }
            else if (homeAffinity)
                ApplyBirthAffinity(sensed, Sensitivity, night, ref response);

            double seconds = (poisonous ? 1 : 3) * World.StepSeconds;
            Energy = Numbers.Finite(Energy + response.Energy(seconds));
            double pressure = StressFromLight(response, night, seconds);
            Stress = Math.Max(0, Math.Min(Capacity(night), Stress + pressure - response.Calm(seconds)));
        }

        private double LengthLoad(int length, double night, bool track)
        {
            double influence = Numbers.Unit(track ? Express(Gene.LengthComfort, night) :
                EffectiveGene(Gene.LengthComfort, night));
            if (influence == 0) return 0;
            double at3 = Math.Max(0, track ? Express(Gene.Length3, night) : Genes[Gene.Length3]);
            double at5 = Math.Max(0, track ? Express(Gene.Length5, night) : Genes[Gene.Length5]);
            double at8 = Math.Max(0, track ? Express(Gene.Length8, night) : Genes[Gene.Length8]);
            double at13 = Math.Max(0, track ? Express(Gene.Length13, night) : Genes[Gene.Length13]);
            double peak = Math.Max(Math.Max(at3, at5), Math.Max(at8, at13));
            if (peak == 0) return 0;
            at3 /= peak;
            at5 /= peak;
            at8 /= peak;
            at13 /= peak;
            double preference;
            if (length <= 3) preference = at3 * length / 3;
            else if (length <= 5) preference = at3 + (at5 - at3) * (length - 3) / 2;
            else if (length <= 8) preference = at5 + (at8 - at5) * (length - 5) / 3;
            else if (length <= 13) preference = at8 + (at13 - at8) * (length - 8) / 5;
            else preference = at13 * 13 / length;
            double rate = 0.3 * influence * Numbers.Unit(1 - preference);
            if (track && rate > 0) ActivateGene(Gene.LengthComfort);
            return rate;
        }

        public void Advance(ColorField field, double night, double seconds, SaverRandom random,
            Action<Cell> crossing, Action<Cell> arrived, World habitat = null,
            ManualSteering manual = null)
        {
            usedGenes = activeGenes = inhibitedGenes = 0;
            bool paused = manual != null && manual.Paused;
            bool fixedTurns = habitat != null && habitat.BrowserBerryRules != null;
            bool squareHabitat = habitat != null && habitat.WidgetSquare != 0;
            double startingCapacity = Capacity(night);
            double previousRatio = Numbers.Unit(Stress / startingCapacity);
            if (!CalmForTailGrowth(night, startingCapacity))
                TailGrowthWait = null;
            else if (!paused)
            {
                double wait = TailGrowthWait ?? TailDwell(night) * random.Between(0.75, 1.25);
                TailGrowthWait = Math.Max(0, wait - seconds);
            }
            if (fixedTurns) SprintRemaining = 0;
            else if (manual == null && SprintRemaining <= 0 && random.Next() < 1 - Math.Exp(-seconds *
                SprintRate(night) * (1 - previousRatio)))
                SprintRemaining = SprintDuration(night);

            double sprintTime = manual == null ? Math.Min(SprintRemaining, seconds) : 0;
            if (sprintTime > 0) ActivateGene(Gene.Sprint);
            SprintRemaining -= sprintTime;
            MovementExposure exposure = MoveAndSample(field, night, seconds, sprintTime / seconds, previousRatio,
                random, crossing, arrived, habitat, manual, fixedTurns);
            if (Body.Count == 0) return;
            if ((Entering || !IsResident) && !VisibleOn(field))
                return;
            if (paused && !exposure.SampledColor && exposure.MissedStress == 0)
            {
                if (squareHabitat && !fixedTurns) TrackStress(previousRatio, previousRatio, seconds);
                return;
            }

            Rgb environment = exposure.Color;
            LightResponse response = exposure.Light;
            if (squareHabitat && (response.Feed > 0 || response.Pressure > 0))
            {
                double strength = habitat.SquareStrength(Body);
                response.Feed *= strength;
                response.Pressure *= strength;
                if (strength > 0) habitat.ConsumeSquares(Body, Express(Gene.SquareRecovery, night));
            }
            double lengthLoad = !squareHabitat || paused ? 0 : LengthLoad(Body.Count, night, true) * seconds;
            Energy = Math.Max(0, Numbers.Finite(Energy + response.Energy(seconds) -
                exposure.ManeuverCost - lengthLoad));
            if (exposure.SampledColor)
                Assimilation += (Numbers.Unit(response.Feed) - Assimilation) * (1 - Math.Exp(-seconds / 12));

            double stressFromLight = exposure.SampledColor ? StressFromLight(response, night, seconds) : 0;
            double stressFromSprint = fixedTurns ? 0 : SprintCost(night) * sprintTime;
            double capacity = Capacity(night);
            double calm = response.Calm(seconds);
            Stress = Math.Max(0, Math.Min(capacity, Stress + stressFromLight + stressFromSprint +
                exposure.ManeuverCost + exposure.MissedStress + lengthLoad - calm));
            CheckTailGrowthBand(night, capacity);
            if (stressFromLight > 0)
                RememberStress(environment, night, seconds);
            if (exposure.SampledColor) ObserveColor(environment, night, seconds);

            Gene? calmCause = exposure.FeedingCause;
            Gene? stressCause = null;
            if (exposure.MissedStress > 0 && exposure.MissedStress >= Math.Max(lengthLoad, Math.Max(stressFromSprint, stressFromLight)))
                stressCause = Gene.MissedMoveStress;
            else if (lengthLoad > 0 && lengthLoad >= Math.Max(stressFromSprint, stressFromLight) && lengthLoad > calm)
                stressCause = Gene.LengthComfort;
            else if (stressFromSprint > stressFromLight && stressFromSprint > calm)
                stressCause = Gene.SprintCost;
            else if (stressFromLight > 0)
                stressCause = exposure.FlickerRaisedPressure ? Gene.FlickerAttraction : Gene.StressBuildup;

            if (!paused && Stress >= capacity)
            {
                SaturatedFor += seconds;
                if (SaturatedFor >= TailDwell(night))
                {
                    EatTail(night);
                    calmCause = Gene.TailRelief;
                }
            }
            else if (Stress < capacity)
                SaturatedFor = 0;

            Affect before = Mood;
            RecordAffect(Stress / capacity, calmCause, stressCause, night);
            if (squareHabitat && Body.Count > 0 && before == Affect.Stressed && Mood == Affect.Calm)
                Ecology.DropAntifruit(habitat, this, night);
            if (Body.Count > 0 && exposure.SampledColor && !paused)
                Spend(environment, night, seconds, random);
            if (squareHabitat)
            {
                if (!fixedTurns) TrackStress(previousRatio, Stress / capacity, seconds);
                double retention = Numbers.Unit(Express(Gene.StressSmoothing, night)) * 0.98;
                SmoothedStress = Numbers.Unit((SmoothedStress ?? previousRatio) * retention +
                    Numbers.Unit(Stress / capacity) * (1 - retention));
                if (retention > 0) ActivateGene(Gene.StressSmoothing);
            }
        }

        private double StressFromLight(LightResponse response, double night, double seconds)
        {
            double stress = response.Pressure * (0.16 + 0.95 * Express(Gene.StressBuildup, night)) * seconds;
            if (stress > 0) ActivateGene(Gene.StressBuildup);
            return stress;
        }

        private void TrackStress(double before, double after, double seconds)
        {
            HighStressSeconds = after >= 0.72 ? Math.Min(ChronicStressLimit, HighStressSeconds + seconds) : 0;
            double spike = Numbers.Unit((after - before - 0.08) / 0.32);
            RecentStressSpike = Math.Max(spike, RecentStressSpike * Math.Exp(-seconds));
        }

        public bool VisibleOn(ColorField field)
        {
            foreach (Cell point in Body)
                if (field.Contains(point)) return true;
            return false;
        }

        private void RememberStress(Rgb color, double night, double seconds)
        {
            double horizon = 6 + 64 * Express(Gene.StressMemory, night);
            StressColor = HasStressColor ? Rgb.Mix(StressColor, color, 1 - Math.Exp(-seconds / horizon)) : color;
            HasStressColor = true;
        }

        private void ObserveColor(Rgb environment, double night, double seconds)
        {
            if (Rgb.Distance(Skin, environment) < 0.045)
            {
                DifferentFor = 0;
                return;
            }
            if (DifferentFor == 0 || Rgb.Distance(DriftColor, environment) > 0.17)
            {
                DifferentFor = 0;
                DriftColor = environment;
            }
            else
                DriftColor = Rgb.Mix(DriftColor, environment, 1 - Math.Exp(-seconds / 7));

            DifferentFor += seconds;
            double rate = 0.016 * Express(Gene.ColorDrift, night);
            if (DifferentFor >= 6 && rate > 0)
                Skin = Rgb.Mix(Skin, DriftColor, 1 - Math.Exp(-seconds * rate));
        }

        public static double SaveChance(double stressFraction, double gene)
        {
            return Numbers.Unit(0.64 * gene + 0.81 * stressFraction);
        }

        public void Spend(Rgb environment, double night, double seconds, SaverRandom random)
        {
            if (PendingGrowth > 0 || Energy < 1)
                return;

            double pressure = Stress / Capacity(night);
            if (!Saving)
                Saving = random.Next() < SaveChance(pressure, Express(Gene.GrowSave, night));
            if (!Saving)
            {
                Energy -= 1;
                PendingGrowth = 1;
                return;
            }
            if (Energy < Body.Count)
                return;

            Rgb shade = Rgb.Mix(Skin, StressColor, Numbers.Unit(Express(Gene.ShedShift, night)));
            if (HasStressColor && Rgb.Distance(shade, environment) < Rgb.Distance(Skin, environment))
            {
                Skin = shade;
                Energy -= Body.Count;
                Saving = false;
            }
            else if (pressure < 0.20 && random.Next() < 1 - Math.Exp(-seconds * 0.12))
                Saving = false;
        }

        public static double LearningDelta(bool calm, double magnitude, double offsetFraction)
        {
            return (calm ? magnitude : -magnitude) + magnitude * Numbers.Signed(offsetFraction);
        }

        public void RecordAffect(double stressFraction, Gene? calmCause, Gene? stressCause, double night)
        {
            Affect next = Affect.Neutral;
            if (stressFraction >= (Mood == Affect.Stressed ? 0.65 : 0.72))
                next = Affect.Stressed;
            else if (stressFraction <= (Mood == Affect.Calm ? 0.29 : 0.22))
                next = Affect.Calm;

            Gene? cause = next == Affect.Calm ? calmCause : stressCause;
            if (next != Mood && next != Affect.Neutral && cause.HasValue)
            {
                double magnitude = 0.08 * Express(Gene.Learning, night);
                double delta = LearningDelta(next == Affect.Calm, magnitude, Genes[Gene.LearningOffset]);
                int index = (int)cause.Value;
                Learned[index] = Numbers.Signed(Learned[index] + delta);
            }
            Mood = next;
        }

        private struct MovementExposure
        {
            public Rgb Color;
            public LightResponse Light;
            public bool SampledColor;
            public Gene? FeedingCause;
            public bool FlickerRaisedPressure;
            public double ManeuverCost;
            public double MissedStress;
        }

        private MovementExposure MoveAndSample(ColorField field, double night, double seconds, double burstFraction,
            double stressFraction, SaverRandom random, Action<Cell> crossing, Action<Cell> arrived,
            World habitat, ManualSteering manual, bool fixedTurns)
        {
            var exposure = new MovementExposure();
            bool paused = manual != null && manual.Paused;
            bool squareHabitat = habitat != null && habitat.WidgetSquare != 0;
            LightResponse? initialLight = null;
            int missed = 0;
            bool canReverse = false;
            if (fixedTurns)
            {
                ConsecutiveMissedMoves = 0;
                IdleColorSeconds = null;
                Motion = paused ? 0 : 1;
                if (paused) return exposure;
            }
            else
            {
                double cruise = Math.Min(50, 1.15 + 3.6 * Express(Gene.Speed, night));
                double variation = random.Between(-1, 1) * Express(Gene.SpeedVariability, night) * stressFraction;
                double target = cruise * Math.Max(0.28, 1 + variation) + burstFraction * (2.8 + cruise);
                double acceleration = (0.58 + 2.5 * Express(Gene.Acceleration, night)) *
                    (1 + 0.06 * Body.Count + 0.88 * stressFraction);
                Speed = Math.Min(50, Numbers.Approach(Speed, target, acceleration * seconds));
                double drive = manual == null ? 4 * Numbers.Unit(Express(Gene.MovementDrive, night)) : 0;
                canReverse = drive > 0;
                if (drive > Speed) ActivateGene(Gene.MovementDrive);
                Motion += Math.Max(Speed, drive) * seconds;
                if (manual != null && manual.Boost && !paused)
                {
                    Cell destination = MoveDestination(habitat, ManualHeading(manual));
                    if (field.Contains(destination) && (habitat == null || !habitat.IsOccupied(destination)))
                        Motion += (2.8 + cruise) * Numbers.Unit(Express(Gene.Sprint, night)) * seconds;
                }
                if (manual != null && manual.SingleMove) Motion = 1;
            }

            while (Motion >= 1)
            {
                Motion -= 1;
                if (paused)
                {
                    missed++;
                    continue;
                }
                bool choosing = !Exiting && manual == null && (!Entering || field.Contains(Body[0]));
                bool flickerWon = false;
                bool jerkTurn = false;
                int fallDrop = 0;
                int fallHeading = habitat != null && habitat.FallingDamage
                    ? habitat.FallHeading(this, random, out fallDrop) : -1;
                bool falling = fallHeading >= 0;
                int next = falling ? fallHeading : manual != null ? ManualHeading(manual) : choosing
                    ? ChooseHeading(field, night, stressFraction, random, habitat, canReverse, out flickerWon, out jerkTurn) : Heading;
                if (next < 0)
                {
                    missed++;
                    continue;
                }
                Cell head = MoveDestination(habitat, next);
                bool browserArena = fixedTurns && field.Contains(Body[0]);
                if (((IsResident || StaysInArena || browserArena) && !field.Contains(head)) ||
                    (browserArena && head.Equals(Body[0])))
                {
                    missed++;
                    continue;
                }
                int cutLayers = 0;
                if (manual != null && manual.TailPass.HasValue && manual.TailPass.Value.Equals(head))
                {
                    if (HasSplitTailAt(head)) cutLayers++;
                    if (manual.TailPassClone != null && manual.TailPassClone.HasSplitTailAt(head)) cutLayers++;
                }
                int landingLayer = habitat == null || falling ? 0 : habitat.LandingLayer(head, cutLayers);
                int jumpHeight = habitat == null || falling ? 0 : habitat.ClimbHeight(this, landingLayer);
                bool boosted = manual != null && manual.Boost && !falling;
                if (manual != null && jumpHeight > 0 && !boosted)
                {
                    missed++;
                    continue;
                }
                if (manual != null)
                {
                    manual.TailPass = null;
                    manual.TailPassClone = null;
                }
                if (boosted)
                {
                    manual.Boost = false;
                    if (jumpHeight == 0 && !fixedTurns) ActivateGene(Gene.Sprint);
                }
                if (browserArena && (falling || landingLayer > 0) &&
                    BrowserBerryAi.HitsForeignSnake(habitat, this, head, random))
                {
                    if (falling) habitat.RecordFall(head);
                    RecentPath.Add(head);
                    Body.Clear();
                    LayerOrder.Clear();
                    SegmentOpacities = null;
                    return exposure;
                }
                int jumpUnits = Math.Max(jumpHeight, boosted ? 1 : 0);
                double maneuver = falling ? 2 * fallDrop / 3.0 : (next != Heading ? 1 : 0) + 2 * jumpUnits;
                if (habitat != null && maneuver != 0)
                {
                    exposure.ManeuverCost += maneuver * ManeuverUnitCost(night, true);
                    ActivateGene(Gene.ManeuverCost);
                    ActivateGene(Gene.MovementCostMultiplier);
                }

                if (!initialLight.HasValue)
                {
                    exposure.Light = SenseBody(field, night, random, squareHabitat, out exposure.Color);
                    exposure.SampledColor = true;
                    initialLight = exposure.Light;
                }
                LightResponse priorLight = exposure.Light;
                if (choosing && !fixedTurns)
                    LastMovingGene = jerkTurn ? Gene.StressJerk : flickerWon ? Gene.FlickerAttraction :
                        (burstFraction > 0 ? Gene.Sprint : Gene.Speed);

                Heading = next;
                if (squareHabitat && !fixedTurns) exposure.MissedStress += ChargeMissedMoves(missed, night, field, habitat);
                missed = 0;
                ConsecutiveMissedMoves = 0;
                IdleColorSeconds = null;
                SplitHeadOpacity = null;
                if (!fixedTurns) ActivateGene(Gene.Speed);
                if (flickerWon) ActivateGene(Gene.FlickerAttraction);
                if (!IsResident && !field.Contains(head))
                    Exiting = true;
                bool releasesTail = Body[Body.Count - 1].Equals(head);
                Body.Insert(0, head);
                if (habitat != null)
                {
                    if (LayerOrder == null) habitat.PlaceInitialLayers(this);
                    else LayerOrder.Insert(0, habitat.NewLayerOrder());
                }
                if (releasesTail)
                    DropTail(true);
                else if (PendingGrowth > 0)
                {
                    PendingGrowth--;
                    if (SegmentOpacities != null) SegmentOpacities.Add(null);
                }
                else if (FruitGrowthAwards != null && FruitGrowthAwards.Count > 0)
                    GrowFromFruit();
                else if (TailGrowthWait == 0)
                {
                    TailGrowthWait = null;
                    if (SegmentOpacities != null) SegmentOpacities.Add(null);
                    Stress = Math.Min(Capacity(night), Stress + TailStress(Gene.TailGrowthCost, night));
                    ActivateGene(Gene.TailGrowthWindow);
                    ActivateGene(Gene.TailGrowthCost);
                }
                else
                    DropTail(true);
                if (Entering && (!IsResident && field.Contains(head) || Body.TrueForAll(field.Contains))) Entering = false;
                Moves++;

                LargestLength = Math.Max(LargestLength, Body.Count);
                RecentPath.Add(head);
                if (RecentPath.Count > LargestLength)
                    RecentPath.RemoveAt(0);

                if (crossing != null)
                {
                    if (squareHabitat) crossing(head);
                    else foreach (Cell point in Body) crossing(point);
                }
                if (falling) habitat.RecordFall(head);
                if (arrived != null)
                {
                    arrived(head);
                    if (TailGrowthWait.HasValue) CheckTailGrowthBand(night, Capacity(night));
                }

                exposure.Light = SenseBody(field, night, random, squareHabitat, out exposure.Color);
                if (choosing && !fixedTurns && exposure.Light.Feed > priorLight.Feed + ResponseTolerance)
                    exposure.FeedingCause = LastMovingGene;
                if (flickerWon && exposure.Light.Pressure > priorLight.Pressure + ResponseTolerance)
                    exposure.FlickerRaisedPressure = true;
            }

            if (squareHabitat && !fixedTurns)
            {
                if ((paused || missed > 0) && !IdleColorSeconds.HasValue) IdleColorSeconds = 0;
                exposure.MissedStress += ChargeMissedMoves(missed, night, field, habitat);
            }
            if (!initialLight.HasValue)
            {
                SampleAmbient(field, night, seconds, random, habitat, ref exposure);
                return exposure;
            }
            if (exposure.Light.Feed <= initialLight.Value.Feed + ResponseTolerance)
                exposure.FeedingCause = null;
            if (exposure.Light.Pressure <= initialLight.Value.Pressure + ResponseTolerance)
                exposure.FlickerRaisedPressure = false;
            return exposure;
        }

        private double ChargeMissedMoves(int count, double night, ColorField field, World habitat)
        {
            if (count == 0) return 0;
            double baseStress = Express(Gene.MissedMoveStress, night);
            double added = 0;
            for (int missed = 0; missed < count; missed++)
            {
                if (ConsecutiveMissedMoves < Int64.MaxValue) ConsecutiveMissedMoves++;
                double weight = ConsecutiveMissedMoves < VisibleStressMiss
                    ? 0.005 * ConsecutiveMissedMoves : ConsecutiveMissedMoves - VisibleStressMiss + 1;
                added += baseStress * weight;
            }
            if (added <= 0) return 0;
            ActivateGene(Gene.MissedMoveStress);
            Cell parked = Body[0];
            ColorChannels channels = Sensitivity;
            if (channels == ColorChannels.None || !field.Contains(parked)) return added;
            Rgb color = field.At(parked).SensitiveChannels(Skin, channels);
            LightResponse response = LightResponse.Sense(Skin, color);
            ApplyBirthAffinity(color, channels, night, ref response, false);
            double affinity = response.Pressure - Numbers.Unit(response.Feed);
            return added * (1 + 0.5 * affinity * habitat.SquareStrengthAt(parked));
        }

        private void SampleAmbient(ColorField field, double night, double seconds,
            SaverRandom random, World habitat, ref MovementExposure exposure)
        {
            if (IdleColorSeconds.HasValue)
            {
                double elapsed = IdleColorSeconds.Value + seconds;
                if (elapsed < IdleColorInterval)
                {
                    IdleColorSeconds = elapsed;
                    return;
                }
                IdleColorSeconds = elapsed % IdleColorInterval;
            }
            exposure.Light = SenseBody(field, night, random, habitat != null && habitat.WidgetSquare != 0, out exposure.Color);
            exposure.SampledColor = true;
        }

        internal int ManualHeading(ManualSteering manual)
        {
            return manual.Heading == (Heading + 2) % Cell.Directions.Length ? Heading : manual.Heading;
        }

        private bool HasSplitTailAt(Cell point)
        {
            return SplitTailOpacity.HasValue && Body.Count > 0 && Body[Body.Count - 1].Equals(point);
        }

        private void DropTail(bool moved = false)
        {
            int tail = Body.Count - 1;
            Body.RemoveAt(tail);
            SplitTailOpacity = null;
            if (LayerOrder != null) LayerOrder.RemoveAt(tail);
            if (!moved && SegmentOpacities != null) SegmentOpacities.RemoveAt(tail);
        }

        private LightResponse SenseBody(ColorField field, double night, SaverRandom random, bool homeAffinity,
            out Rgb color)
        {
            ColorChannels channels = Sensitivity;
            color = field.Average(Body).SensitiveChannels(Skin, channels);
            if (channels == ColorChannels.None) return new LightResponse();
            LightResponse response = LightResponse.Sense(Skin, color);
            if (homeAffinity)
                ApplyBirthAffinity(color, channels, night, ref response);
            var cells = new HashSet<Cell>();
            int samples = 0;
            foreach (Cell point in Body)
            {
                if (!field.Contains(point)) continue;
                cells.Add(point);
                samples++;
            }
            int overlaps = samples - cells.Count;
            if (overlaps == 0) return response;
            if (Genes[Gene.SelfFeeding] <= 0)
            {
                InhibitGene(Gene.SelfFeeding);
                return response;
            }
            if (random.Next() >= Express(Gene.SelfFeeding, night)) return response;

            Rgb withSkin = Rgb.Mix(color, Skin, 0.05 * overlaps / samples);
            double addedFeed = LightResponse.Sense(Skin, withSkin).Feed;
            if (addedFeed > response.Feed)
            {
                response.Feed = addedFeed;
                ActivateGene(Gene.SelfFeeding);
            }
            return response;
        }

        private void ApplyBirthAffinity(Rgb sensed, ColorChannels channels, double night, ref LightResponse response,
            bool track = true)
        {
            double strength = track ? Express(Gene.BirthColorFeed, night) : EffectiveGene(Gene.BirthColorFeed, night);
            if (strength == 0) return;
            Rgb home = BirthColor.GetValueOrDefault(Skin).SensitiveChannels(sensed, channels);
            double dr = home.R - sensed.R, dg = home.G - sensed.G, db = home.B - sensed.B;
            double distance = Math.Sqrt(dr * dr + dg * dg + db * db);
            double gradient = track ? Express(Gene.BirthColorGradient, night) : EffectiveGene(Gene.BirthColorGradient, night);
            double steepness = 4 + 56 * Numbers.Unit(gradient);
            double homeFeed = (1 + strength) * Math.Exp(-steepness * distance);
            if (homeFeed <= response.Feed) return;
            response.Feed = homeFeed;
            response.Pressure *= 1 - Numbers.Unit(homeFeed);
            if (track)
            {
                ActivateGene(Gene.BirthColorFeed);
                if (distance > 0) ActivateGene(Gene.BirthColorGradient);
            }
        }

        private int ChooseHeading(ColorField field, double night, double stressFraction,
            SaverRandom random, World habitat, bool canReverse, out bool flickerWon, out bool jerkTurn)
        {
            jerkTurn = false;
            bool browserMode = habitat != null && habitat.BrowserBerryRules != null;
            bool nesting = habitat != null && habitat.HasEgg(Id);
            int? nestHeading = nesting ? habitat.NestHeading(this) : null;
            if (nestHeading.HasValue && (!browserMode ||
                BrowserBerryAi.CanMoveTo(habitat, this, MoveDestination(habitat, nestHeading.Value))))
            {
                flickerWon = false;
                return nestHeading.Value;
            }
            if (browserMode)
            {
                flickerWon = false;
                return BrowserBerryAi.ChooseHeading(habitat, this, random);
            }
            if (habitat != null && habitat.WidgetSquare != 0)
            {
                int jerk = TryStressJerk(field, habitat, night, random);
                if (jerk >= 0)
                {
                    flickerWon = false;
                    jerkTurn = true;
                    return jerk;
                }
            }
            double best = Double.NegativeInfinity, bestWithoutFlicker = best;
            int selected = -1, withoutFlicker = -1;
            int opposite = (Heading + 2) % Cell.Directions.Length;
            bool hasFreeDirection = false;
            double flicker = (1 - stressFraction) * Express(Gene.FlickerAttraction, night);
            double radius = habitat == null ? 0 : Express(Gene.VisionRadius, night);
            Cell? fruit = habitat == null ? null : habitat.FindVisibleFruit(Body[0], radius, this);
            Cell? repellent = habitat == null ? null : habitat.FindVisibleFruit(Body[0], radius, this, true);
            if (fruit.HasValue || repellent.HasValue) ActivateGene(Gene.VisionRadius);
            for (int candidate = 0; candidate < Cell.Directions.Length; candidate++)
            {
                Cell next = Body[0].Move(Cell.Directions[candidate]);
                bool inside = field.Contains(next);
                if (!inside && (IsResident || StaysInArena || nesting)) continue;

                double jitter = random.Between(-0.14, 0.14);
                if (candidate == opposite) continue;

                double color = inside ? Rgb.Distance(Skin, field.At(next).SensitiveChannels(Skin, Sensitivity)) : 0.46;
                double baseScore = -color + (candidate == Heading ? 0.07 : 0) + jitter;
                if (fruit.HasValue && inside)
                    baseScore += 13 * (World.FoodDistance(Body[0], fruit.Value) - World.FoodDistance(next, fruit.Value));
                if (repellent.HasValue && inside)
                {
                    int distance = World.FoodDistance(next, repellent.Value);
                    baseScore += 4 * (distance - World.FoodDistance(Body[0], repellent.Value));
                    if (distance == 0) baseScore -= 13;
                }
                int jumpHeight = habitat == null ? 0 : habitat.JumpHeight(this, next);
                if (jumpHeight > 0)
                    baseScore -= 4 + 2 * jumpHeight * ManeuverUnitCost(night);
                else if (habitat != null || !Body.Contains(next))
                    hasFreeDirection = true;
                double score = baseScore + (inside ? flicker * field.Flicker(next, Sensitivity) : 0);
                if (baseScore > bestWithoutFlicker) { bestWithoutFlicker = baseScore; withoutFlicker = candidate; }
                if (score > best) { best = score; selected = candidate; }
            }

            if (canReverse && !hasFreeDirection)
            {
                Cell rear = Body[0].Move(Cell.Directions[opposite]);
                if (field.Contains(rear) && !(habitat == null ? Body.Contains(rear) : habitat.IsOccupied(rear)))
                {
                    ActivateGene(Gene.MovementDrive);
                    flickerWon = false;
                    return opposite;
                }
            }
            flickerWon = selected != withoutFlicker;
            return selected;
        }

        private Cell MoveDestination(World habitat, int heading)
        {
            return habitat == null ? Body[0].Move(Cell.Directions[heading]) : habitat.MoveDestination(Body[0], heading);
        }

        private int TryStressJerk(ColorField field, World habitat, double night, SaverRandom random)
        {
            double chronic = Numbers.Unit((HighStressSeconds - ChronicStressStart) / (ChronicStressLimit - ChronicStressStart));
            double signal = 2 * chronic + 4 * RecentStressSpike;
            if (signal == 0) return -1;
            double rate = Express(Gene.StressJerk, night);
            if (rate == 0 || random.Next() >= Numbers.Unit(rate * signal)) return -1;

            if (SprintRemaining > 0 || random.Next() >= 0.5)
            {
                int firstTurn = random.Next() < 0.5 ? -1 : 1;
                for (int choice = 0; choice < 2; choice++)
                {
                    int turn = choice == 0 ? firstTurn : -firstTurn;
                    int heading = (Heading + turn + 4) % 4;
                    Cell destination = Body[0].Move(Cell.Directions[heading]);
                    if (!field.Contains(destination) || habitat.IsOccupied(destination)) continue;
                    ActivateGene(Gene.StressJerk);
                    return heading;
                }
            }
            if (SprintRemaining <= 0)
            {
                SprintRemaining = SprintDuration(night);
                ActivateGene(Gene.StressJerk);
            }
            return -1;
        }
    }

    [DataContract]
    internal sealed class FruitGrowthAward
    {
        internal BigInteger WholeSquares { get; private set; }
        [DataMember(Name = "partialSquare", EmitDefaultValue = false)] internal double PartialSquare { get; private set; }

        [DataMember(Name = "wholeSquares", EmitDefaultValue = false)]
        private string SavedWholeSquares
        {
            get { return WholeSquares.IsZero ? null : WholeSquares.ToString(CultureInfo.InvariantCulture); }
            set
            {
                BigInteger count;
                WholeSquares = BigInteger.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out count)
                    ? count : BigInteger.MinusOne;
            }
        }

        internal FruitGrowthAward(double value)
        {
            WholeSquares = new BigInteger(value);
            PartialSquare = value % 1;
        }

        internal bool HasSquares { get { return WholeSquares.Sign > 0 || PartialSquare > 0; } }
        internal bool IsValid { get { return WholeSquares.Sign >= 0 && PartialSquare >= 0 && PartialSquare < 1 && HasSquares; } }

        internal double TakeSquare()
        {
            if (WholeSquares.Sign > 0)
            {
                WholeSquares--;
                return 1;
            }
            double opacity = PartialSquare;
            PartialSquare = 0;
            return opacity;
        }
    }
}
