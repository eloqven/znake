using System;
using System.Collections.Generic;

namespace Znake.Tests
{
    internal static class BrowserBerryAiTests
    {
        internal static void Run()
        {
            OneMovePerTurnWithoutPacingGenes();
            DeadEndsReverseAndClosedCellsDoNotPark();
            RecordedSelfTrapsCanClimb();
            SelfClimbRetainsLayerCostAndTailMass();
            ManualPauseAndSingleStepWork();
            AdultsSeekAcrossTheBoard();
            WrapAffectsBothTargetAndMove();
            ChildrenUseAdventureAndBecomeIndependent();
            DependentForagingFiltersBeforeRanking();
            FamilyBodyProtectionKeepsHeadContact();
            HatchingStartsADependentChild();
            BerryColorsAreAnOptionalPreference();
            CollisionRiskBreaksATargetTie();
            OpenSpaceAndSnakeColorsGuideWandering();
        }

        private static void OneMovePerTurnWithoutPacingGenes()
        {
            World world = Arena(new Cell(8, 8));
            Snake snake = world.Snakes[0];
            var field = ColorGrid.Uniform(world.Width, world.Height, snake.Skin);
            long moves = snake.Moves;
            world.Step(field, 0);
            TestRunner.Check(snake.Moves == moves + 1, "Browser AI moves on the first turn from rest");

            Gene[] pacing = { Gene.Speed, Gene.Acceleration, Gene.SpeedVariability, Gene.MovementDrive,
                Gene.Sprint, Gene.SprintDuration, Gene.SprintFrequency, Gene.SprintCost, Gene.MissedMoveStress };
            foreach (Gene gene in pacing) snake.Genes[gene] = 1;
            snake.Speed = 50;
            snake.Motion = 0.99;
            snake.SprintRemaining = 4;
            snake.ConsecutiveMissedMoves = 5;
            snake.IdleColorSeconds = 1;
            for (int turn = 2; turn <= 5; turn++)
            {
                Cell before = snake.Body[0];
                world.Step(field, 0);
                TestRunner.Check(snake.Moves == moves + turn && world.BoardDistance(before, snake.Body[0]) == 1,
                    "Browser AI takes exactly one grid step per turn regardless of pacing genes and prior speed");
                TestRunner.Check(Array.TrueForAll(pacing, gene => snake.GeneActivity(gene) == 0),
                    "Browser AI leaves pacing, sprint, and missed-move genes inactive");
            }
            TestRunner.Check(snake.SprintRemaining == 0 && snake.ConsecutiveMissedMoves == 0 && !snake.IdleColorSeconds.HasValue,
                "Browser AI clears sprint and parking timers from earlier turns");
        }

        private static void DeadEndsReverseAndClosedCellsDoNotPark()
        {
            World world = Arena(new Cell(1, 0), width: 2, height: 1);
            world.BrowserBerryRules.Walls = true;
            Snake snake = world.Snakes[0];
            snake.Body.Add(new Cell(0, 0));
            MoveOnce(world, snake);
            TestRunner.Check(snake.Moves == 1 && snake.Body[0].Equals(new Cell(0, 0)) && snake.Body.Count == 2 &&
                snake.GeneActivity(Gene.MovementDrive) == 0,
                "A trapped snake reverses into its vacating tail without Movement Drive");

            world = Arena(new Cell(0, 0), width: 1, height: 1);
            snake = world.Snakes[0];
            snake.Genes[Gene.MissedMoveStress] = 1;
            for (int turn = 0; turn < 6; turn++) MoveOnce(world, snake);
            TestRunner.Check(snake.Moves == 0 && snake.ConsecutiveMissedMoves == 0 &&
                !snake.IdleColorSeconds.HasValue && snake.GeneActivity(Gene.MissedMoveStress) == 0,
                "A one-cell board has no legal move and does not accumulate parking penalties");
        }

        private static void RecordedSelfTrapsCanClimb()
        {
            // Exact recorded bodies from seed 6723381, 2026-12-05 04:39,
            // snake 5 at ticks 875 and 2251, including the wrapped enclosure.
            int[][] coordinates = {
                new[] {20,34,21,34,22,34,23,34,24,34,25,34,25,33,25,32,24,32,23,32,
                    22,32,22,33,21,33,20,33,19,33,19,34,19,35,20,35,21,35,22,35,
                    23,35,23,36,23,37,23,38,24,38,24,39,25,39,26,39,27,39,28,39},
                new[] {91,37,91,36,91,35,0,35,1,35,1,36,1,37,0,37,0,38,91,38,
                    90,38,90,37,90,36,90,35,90,34,90,33}
            };
            for (int fixture = 0; fixture < coordinates.Length; fixture++)
            {
                World world = Arena(new Cell(coordinates[fixture][0],coordinates[fixture][1]), fixture == 0 ? 2 : 1,92,52);
                Snake snake=world.Snakes[0];
                snake.Body.Clear();
                for(int i=0;i<coordinates[fixture].Length;i+=2)
                    snake.Body.Add(new Cell(coordinates[fixture][i],coordinates[fixture][i+1]));
                snake.Genes[Gene.ManeuverCost]=0.005;
                snake.Genes[Gene.MovementCostMultiplier]=1;
                snake.Energy=0.8;
                snake.MutatedChannels=ColorChannels.None;
                Cell original=snake.Body[0];
                int length=snake.Body.Count;
                var before=new List<Cell>(snake.Body);
                world.EnsureLayers();
                foreach(Cell direction in Cell.Directions)
                {
                    Cell target=world.MoveDestination(original,Array.IndexOf(Cell.Directions,direction));
                    TestRunner.Check(before.Contains(target) && BrowserBerryAi.CanMoveTo(world,snake,target),
                        "Each own-body neighbor is a legal climb in the recorded trap");
                }
                MoveOnce(world,snake);
                TestRunner.Check(world.Snakes.Contains(snake) && snake.Moves==1 && !snake.Body[0].Equals(original),
                    "Recorded self-enclosure escapes on the next step rather than waiting for tail erosion");
                TestRunner.Check(before.Contains(snake.Body[0]) && world.HeadLayer(snake)>=1 && snake.Body.Count==length,
                    "Escape is a genuine layered self-crossing with no sacrificed length");
                TestRunner.Check(snake.LayerOrder.Count==snake.Body.Count && snake.Energy<0.8,
                    "Self-climb preserves segment layers and charges energy");
            }
        }

        private static void SelfClimbRetainsLayerCostAndTailMass()
        {
            World world=Arena(new Cell(8,8),0);
            Snake snake=world.Snakes[0];
            snake.Body.AddRange(new[]{new Cell(7,8),new Cell(7,7),new Cell(8,7),new Cell(9,7),new Cell(9,8),new Cell(9,9)});
            snake.SetTailFraction(0.35);
            snake.MutatedChannels=ColorChannels.None;
            snake.Energy=0.8;
            snake.Genes[Gene.ManeuverCost]=0.005;
            snake.Genes[Gene.MovementCostMultiplier]=1;
            AddBerry(world,new Cell(9,8),snake.Skin);
            // Directly inspect selection before eating so growth is not part of this fixture.
            world.EnsureLayers();
            TestRunner.Check(BrowserBerryAi.ChooseHeading(world,snake,new SaverRandom(42))==0,
                "A highly attractive fruit on own body is reachable, not categorically blocked");
            world.Fruits.Clear();world.Vines.Clear();
            world.Manual=new ManualSteering {Heading=0,Paused=false,Boost=true,SingleMove=true};
            var units=snake.TailUnits;
            int count=snake.Body.Count;
            MoveOnce(world,snake);
            TestRunner.Check(snake.Body[0].Equals(new Cell(9,8)) && world.HeadLayer(snake)==1 &&
                snake.Body.Count==count && snake.TailUnits==units,
                "Crossing retains exact fractional length and actual stacked geometry");
        }

        private static void ManualPauseAndSingleStepWork()
        {
            World world = Arena(new Cell(8, 8));
            Snake snake = world.Snakes[0];
            world.Manual = new ManualSteering { Heading = 0 };
            MoveOnce(world, snake);
            TestRunner.Check(snake.Moves == 0 && snake.Body[0].Equals(new Cell(8, 8)), "Browser mode honors manual pause");

            world.Manual.Paused = false;
            world.Manual.SingleMove = true;
            MoveOnce(world, snake);
            TestRunner.Check(snake.Moves == 1 && snake.Body[0].Equals(new Cell(9, 8)), "Browser mode honors a manual single step");
        }

        private static void AdultsSeekAcrossTheBoard()
        {
            var north = new Cell(8, 2);
            var east = new Cell(19, 8);
            World world = Arena(new Cell(8, 8));
            Snake snake = world.Snakes[0];
            AddBerry(world, north, snake.Skin);
            AddBerry(world, east, snake.Skin);
            AddStationary(world, new Cell(8, 6), snake.Skin);
            TestRunner.Check(!world.FindVisibleFruit(snake.Body[0], 5, snake).HasValue,
                "The existing five-square vision finds neither distant berry");
            MoveOnce(world, snake);
            TestRunner.Check(snake.Body[0].Equals(new Cell(8, 7)),
                "Browser AI chases the nearest berry beyond five squares through another snake");

            world = Arena(new Cell(8, 8));
            snake = world.Snakes[0];
            snake.Genes[Gene.FoodSeeking] = 1;
            AddBerry(world, north, snake.Skin);
            AddBerry(world, east, snake.Skin);
            MoveOnce(world, snake);
            TestRunner.Check(snake.Body[0].Equals(new Cell(9, 8)), "Positive food seeking can select the farthest berry");

            world = Arena(new Cell(8, 8));
            snake = world.Snakes[0];
            snake.Genes[Gene.FoodSeeking] = -1;
            AddBerry(world, new Cell(8, 7), snake.Skin);
            AddBerry(world, new Cell(9, 8), snake.Skin);
            MoveOnce(world, snake);
            TestRunner.Check(snake.Body[0].Equals(new Cell(8, 9)), "Negative 100 percent food seeking avoids nearby berries");
        }

        private static void WrapAffectsBothTargetAndMove()
        {
            foreach (bool walls in new[] { false, true })
            {
                World world = Arena(new Cell(0, 10), 1);
                world.BrowserBerryRules.Walls = walls;
                Snake snake = world.Snakes[0];
                AddBerry(world, new Cell(23, 10), snake.Skin);
                AddBerry(world, new Cell(0, 16), snake.Skin);
                MoveOnce(world, snake);
                Cell destination = walls ? new Cell(0, 11) : new Cell(23, 10);
                TestRunner.Check(snake.Body[0].Equals(destination),
                    walls ? "Walls use unwrapped nearest-berry distance" : "A wrap-nearest berry is eaten across the boundary");
            }
        }

        private static void ChildrenUseAdventureAndBecomeIndependent()
        {
            World world = Arena(new Cell(10, 8));
            Snake child = world.Snakes[0];
            Snake parent = AddStationary(world, new Cell(18, 8), child.Skin);
            child.DependentParentId = parent.Id;
            var berry = new Cell(10, 2);
            AddBerry(world, berry, child.Skin);
            MoveOnce(world, child);
            TestRunner.Check(child.Body[0].Equals(new Cell(11, 8)), "A dependent follows its parent when berries lie beyond five cells");
            child.Genes[Gene.Adventure] = 1;
            MoveOnce(world, child);
            TestRunner.Check(child.Body[0].Equals(new Cell(11, 7)), "Adventure expands the child's foraging radius");

            child.Genes[Gene.Adventure] = 0;
            child.Body.Add(new Cell(11, 8));
            child.LayerOrder.Add(world.NewLayerOrder());
            int distance = world.BoardDistance(child.Body[0], berry);
            MoveOnce(world, child);
            TestRunner.Check(child.DependentParentId == null && world.BoardDistance(child.Body[0], berry) == distance - 1,
                "Outgrowing a parent permanently restores board-wide targeting");
        }

        private static void HatchingStartsADependentChild()
        {
            World world = Arena(new Cell(8, 8));
            Snake parent = world.Snakes[0];
            parent.AgentToken = "parent";
            var clock = new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero);
            world.Eggs = new Dictionary<long, Egg> { { parent.Id, new Egg
            {
                Position = parent.Body[0], Parent = SpeciesTemplate.FromSnake(parent), DueUtcTicks = clock.UtcTicks
            } } };
            world.Step(ColorGrid.Uniform(world.Width, world.Height, parent.Skin), 0, clock);
            TestRunner.Check(world.Snakes.Count == 2 && world.Snakes[1].DependentParentId == parent.Id,
                "A hatchling begins dependent when it hatches with its living parent");
        }

        private static void DependentForagingFiltersBeforeRanking()
        {
            World world = Arena(new Cell(8, 8));
            world.BrowserBerryRules.Walls = true;
            Snake child = world.Snakes[0];
            Snake parent = AddStationary(world, new Cell(16, 8), child.Skin);
            child.DependentParentId = parent.Id;
            child.Genes[Gene.FoodSeeking] = 1;
            var nearby = new Cell(8, 7);
            AddBerry(world, nearby, child.Skin);
            AddBerry(world, new Cell(13, 8), child.Skin);
            TestRunner.Near(world.BabyForagingRadius(child).Value, 1.5, 0,
                "A baby approaching its parent uses the same limited radius for display and berry eligibility");
            MoveOnce(world, child);
            TestRunner.Check(child.Body[0].Equals(nearby),
                "Farthest-berry preference ranks only berries within the approach radius");

            parent.Body[0] = new Cell(12, 7);
            world.Manual = new ManualSteering { Heading = child.Heading };
            MoveOnce(world, child);
            TestRunner.Near(world.BabyForagingRadius(child).Value, 5, 0,
                "Reaching the parent expands the foraging radius even during manual pause");

            world.BrowserBerryRules.LifelongBond = true;
            child.Body.Add(new Cell(8, 8));
            child.LayerOrder.Add(world.NewLayerOrder());
            MoveOnce(world, child);
            TestRunner.Check(world.DependentParent(child) == parent && child.ReachedParent,
                "A lifelong bond survives outgrowth");
            world.Snakes.Remove(parent);
            MoveOnce(world, child);
            TestRunner.Check(!child.DependentParentId.HasValue && !world.BabyForagingRadius(child).HasValue,
                "Losing a parent releases the bond and hides its circle on the same turn");
        }

        private static void FamilyBodyProtectionKeepsHeadContact()
        {
            foreach (string contact in new[] { "parent body", "sibling body", "unrelated body", "parent head" })
            {
                World world = Arena(new Cell(8, 8));
                Snake child = world.Snakes[0];
                bool head = contact == "parent head";
                Snake parent = AddStationary(world, new Cell(head ? 9 : 10, 8), new Rgb(1, 1, 1));
                Snake obstacle = parent;
                if (contact == "sibling body" || contact == "unrelated body")
                    obstacle = AddStationary(world, new Cell(11, 8), parent.Skin);
                if (contact == "sibling body")
                {
                    obstacle.DependentParentId = parent.Id;
                    parent.Body.Add(new Cell(14, 8));
                    parent.Body.Add(new Cell(15, 8));
                }
                child.DependentParentId = parent.Id;
                if (!head)
                {
                    obstacle.Body.Add(new Cell(9, 8));
                    obstacle.Body.Add(new Cell(10, 9));
                }
                child.Energy = 0.8;
                child.MutatedChannels = ColorChannels.None;
                child.Genes[Gene.ManeuverCost] = 0.05;
                child.Genes[Gene.MovementCostMultiplier] = 1;
                world.Manual = new ManualSteering { Heading = 0, Paused = false, Boost = true };
                MoveOnce(world, child);
                bool protectedBody = contact == "parent body" || contact == "sibling body";
                TestRunner.Check(world.Snakes.Contains(child) == protectedBody,
                    "Only dependent family body contact is protected: " + contact);
                if (protectedBody)
                {
                    TestRunner.Check(child.Body[0].Equals(new Cell(9, 8)), "Protected contact allows an actual landing");
                    TestRunner.Check(child.Energy < 0.8, "A protected family landing still charges physical climb cost");
                }
            }
        }

        private static void BerryColorsAreAnOptionalPreference()
        {
            foreach (bool prefer in new[] { false, true })
            {
                World world = Arena(new Cell(8, 8));
                world.BrowserBerryRules.PreferBerryColors = prefer;
                Snake snake = world.Snakes[0];
                AddBerry(world, new Cell(8, 2), new Rgb(1, 1, 1));
                AddBerry(world, new Cell(15, 8), snake.Skin);
                MoveOnce(world, snake);
                TestRunner.Check(snake.Body[0].Equals(prefer ? new Cell(9, 8) : new Cell(8, 7)),
                    "Berry color changes target selection only with the preference enabled");
            }
        }

        private static void CollisionRiskBreaksATargetTie()
        {
            World world = Arena(new Cell(8, 8));
            Snake snake = world.Snakes[0];
            AddBerry(world, new Cell(12, 4), snake.Skin);
            Snake obstacle = AddStationary(world, new Cell(9, 8), new Rgb(1, 1, 1));
            obstacle.Body.Add(new Cell(10, 8));
            MoveOnce(world, snake);
            TestRunner.Check(snake.Body[0].Equals(new Cell(8, 7)), "Browser scoring favors the safer of two equally short moves");
        }

        private static void OpenSpaceAndSnakeColorsGuideWandering()
        {
            World world = Arena(new Cell(0, 1), 1);
            world.BrowserBerryRules.Walls = true;
            Snake snake = world.Snakes[0];
            MoveOnce(world, snake);
            TestRunner.Check(snake.Body[0].Equals(new Cell(1, 1)), "Open space draws a snake away from the wall without a target");

            foreach (bool matching in new[] { true, false })
            {
                world = Arena(new Cell(8, 8));
                snake = world.Snakes[0];
                AddStationary(world, new Cell(8, 5), matching ? snake.Skin : new Rgb(1, 1, 1));
                MoveOnce(world, snake);
                TestRunner.Check((snake.Body[0].Y == 7) == matching, "Other snake colors attract or repel independently of berry color preference");
            }
        }

        private static World Arena(Cell head, int heading = 0, int width = 24, int height = 20)
        {
            var world = new World(width, height, 42, null, 8) { BrowserBerryRules = new BrowserBerryOptions() };
            world.Snakes[0] = new Snake(world.Snakes[0].Id, true, new Genome(), new Rgb(0, 0, 0),
                new List<Cell> { head }, heading);
            return world;
        }

        private static Snake AddStationary(World world, Cell head, Rgb skin)
        {
            var snake = new Snake(world.NewId(), false, new Genome(), skin, new List<Cell> { head }, 0)
                { AgentToken = "stationary" };
            world.Snakes.Add(snake);
            return snake;
        }

        private static void AddBerry(World world, Cell point, Rgb tone)
        {
            var vine = new Vine(world.NewId(), new Genome(), tone);
            world.Vines.Add(vine);
            world.Fruits.Add(new Fruit(world.NewId(), vine, point, 60));
        }

        private static void MoveOnce(World world, Snake snake)
        {
            world.Step(ColorGrid.Uniform(world.Width, world.Height, snake.Skin), 0);
        }
    }
}
