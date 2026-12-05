using System;
using System.Linq;
namespace Znake.Tests
{
    internal static class VineRegenerationTests
    {
        public static void Run()
        {
            {
                Rgb green=Rgb.StartingGreen, hostile=Rgb.FromBytes(225,22,170);
                World w=new World(12,9,139,null) {VineRegeneration=true,VineShrinkRate=0};
                using(var stream=new System.IO.MemoryStream()){
                    var serializer=new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(World));
                    serializer.WriteObject(stream,w);stream.Position=0;
                    TestRunner.Check(((World)serializer.ReadObject(stream)).VineRegeneration,"Regeneration mode persists in checkpoint");
                }
                var vine=Add(w,green,0.1);
                w.SampleField(ColorGrid.Uniform(12,9,green),0);
                double before=vine.Nutrition;
                uint rng=w.RandomState;
                Ecology.Advance(w,1,0);
                TestRunner.Near(vine.Nutrition,before+0.4,1e-9,"Matching terrain restores peak-scaled nutrients");
                TestRunner.Check(w.RandomState==rng,"Regeneration consumes no RNG");
                w.Fruits.Add(new Fruit(w.NewId(),vine,new Cell(7,7),100));
                before=vine.Nutrition;
                Ecology.Advance(w,1,0);
                TestRunner.Near(vine.Nutrition,before,1e-9,"Own living fruit blocks recovery");
                w.Fruits.Clear();
                var other=new Vine(w.NewId(),new Genome(),hostile);
                w.Fruits.Add(new Fruit(w.NewId(),other,new Cell(7,7),100));
                Ecology.Advance(w,1,0);
                TestRunner.Check(vine.Nutrition>before,"Other vines' fruit does not block recovery");
                w.Fruits.Clear();
                SetHalf(vine); w.SampleField(ColorGrid.Uniform(12,9,hostile),0);
                Ecology.Advance(w,1,0);
                TestRunner.Check(vine.Nutrition>2&&vine.Nutrition<2.4,"Hostile color reduces recovery");
                SetHalf(vine); w.SampleField(ColorGrid.Uniform(12,9,green),1);
                vine.Genes[Gene.NightBoost]=1;
                Ecology.Advance(w,1,1);
                TestRunner.Near(vine.Nutrition,2.8,1e-9,"NightBoost modulates recovery");
                Ecology.Advance(w,20,1);
                TestRunner.Near(vine.Nutrition,4,1e-9,"Recovery never exceeds original capacity");
                SetHalf(vine); vine.Genes[Gene.SquareRecovery]=0;
                Ecology.Advance(w,1,1);
                TestRunner.Near(vine.Nutrition,2,1e-9,"Zero recovery allele produces no recovery");
                vine.Genes[Gene.SquareRecovery]=-0.1;
                Ecology.Advance(w,1,1);
                TestRunner.Near(vine.Nutrition,2,1e-9,"Negative recovery allele does not create a second decay rule");
                foreach(double rate in new[]{0.0,0.01,0.1,1.0}){
                    string baseline=RunFixture(false,rate);
                    string first=RunFixture(true,rate);
                    string second=RunFixture(true,rate);
                    TestRunner.Check(first==second,"Seeded regeneration run repeats at shrink "+rate);
                    Console.WriteLine("VINE EXPERIMENT shrink={0:R} baseline {1} regeneration {2}",rate,baseline,first);
                }
                RebirthCompletesAndInherits(false);
                RebirthCompletesAndInherits(true);
                FinalFruitPreservesRebirthFootprint();
                InactiveSingleSquareStaysInert();
            }
        }
        private static void RebirthCompletesAndInherits(bool widget)
        {
            var w = new World(12, 9, 139, null, widget ? 24 : 0);
            var genes = new Genome();
            genes[Gene.SquareRecovery] = 0.314159;
            var vine = new Vine(w.NewId(), genes, Rgb.FromBytes(21, 144, 233))
            {
                Inactive = widget,
                LastSquare1 = new Cell(4, 3),
                LastSquare2 = new Cell(3, 3),
                NextFruitIn = 1000
            };
            w.Vines.Add(vine);
            w.Snakes.Clear();
            int before = w.Snakes.Count;
            uint seed = 0;
            while (new SaverRandom(seed).Next() >= 1.0 / 987) seed++;
            w.RandomState = seed;
            w.Step(ColorGrid.Uniform(12, 9, Rgb.StartingGreen), 0);
            TestRunner.Check(w.Snakes.Count == before + 1,
                (widget ? "Widget" : "native") + " empty vine rebirth completes the ecology tick");
            Snake born = w.Snakes[w.Snakes.Count - 1];
            TestRunner.Check(born.Body.Count == 2 &&
                born.Body[0].Equals(new Cell(4,3)) && born.Body[1].Equals(new Cell(3,3)) &&
                born.Genes.Values.SequenceEqual(vine.Genes.Values) && born.Skin.Equals(vine.FruitColor),
                (widget ? "Widget" : "native") + " rebirth inherits footprint, genes and color exactly");
        }

        private static void FinalFruitPreservesRebirthFootprint()
        {
            var w = new World(12, 9, 139, null);
            w.Snakes.Clear();
            var vine = new Vine(w.NewId(), new Genome(), Rgb.StartingGreen) { NextFruitIn = 0 };
            vine.Squares.Add(new VineSquare(new Cell(0, 0), Rgb.StartingGreen, 0.5));
            vine.Squares.Add(new VineSquare(new Cell(1, 0), Rgb.StartingGreen, 0.5));
            w.Vines.Add(vine);
            w.VineShrinkRate = 0;
            Ecology.Advance(w, World.StepSeconds, 0);
            TestRunner.Check(vine.Squares.Count == 0 && w.Fruits.Any(f => f.VineId == vine.Id) &&
                vine.LastSquare1.HasValue && vine.LastSquare2.HasValue &&
                new[] { vine.LastSquare1.Value, vine.LastSquare2.Value }.Distinct().Count() == 2,
                "Final fruit spending preserves both coordinates required for later rebirth");
        }

        private static void InactiveSingleSquareStaysInert()
        {
            var w = new World(12, 9, 139, null, 24);
            var vine = new Vine(w.NewId(), new Genome(), Rgb.StartingGreen)
            {
                Inactive = true,
                LastSquare1 = new Cell(3, 3),
                LastSquare2 = new Cell(2, 3),
                NextFruitIn = 0
            };
            vine.Squares.Add(new VineSquare(new Cell(3, 3), Rgb.StartingGreen, 2));
            w.Vines.Add(vine);
            int before = w.Snakes.Count;
            w.RandomState = 987;
            Ecology.Advance(w, World.StepSeconds, 0);
            TestRunner.Check(w.Snakes.Count == before && w.Fruits.All(f => f.VineId != vine.Id),
                "Inactive nonempty widget vine remains gated and cannot make fruit or rebirth");
        }

        private static Vine Add(World w,Rgb tone,double gene)
        {
            var g=new Genome();g[Gene.SquareRecovery]=gene;
            var v=new Vine(w.NewId(),g,tone){NextFruitIn=1000};
            v.Squares.Add(new VineSquare(new Cell(4,4),tone,2){Nutrients=1});
            v.Squares.Add(new VineSquare(new Cell(5,4),tone,2){Nutrients=1});
            w.Vines.Add(v);return v;
        }
        private static void SetHalf(Vine v){foreach(var s in v.Squares)s.Nutrients=s.Peak/2;}
        private static string RunFixture(bool enabled,double rate)
        {
            var w=new World(12,9,139,null){VineRegeneration=enabled,VineShrinkRate=rate};
            var v=Add(w,Rgb.StartingGreen,0.1);
            v.NextFruitIn=0;
            var grid=ColorGrid.Uniform(12,9,Rgb.StartingGreen);
            int produced=0;
            for(int tick=0;tick<375;tick++){
                w.SampleField(grid,0);
                Ecology.Advance(w,World.StepSeconds,0);
                produced+=w.Fruits.Count;w.Fruits.Clear();
            }
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,"nutrition={0:F4}, squares={1}, fruits={2}",v.Nutrition,v.Squares.Count,produced);
        }
    }
}