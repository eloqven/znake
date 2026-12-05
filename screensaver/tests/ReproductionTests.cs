using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.Serialization.Json;

namespace Znake.Tests
{
    internal static class ReproductionTests
    {
        private static BigInteger Mass(Snake s)
        { return (s.Body.Count-1)*LengthArithmetic.One+s.TailUnits; }

        internal static void Run()
        {
            TestRunner.Check(Reproduction.Threshold(0,0)==21 && Reproduction.Threshold(0,0.99)==21, "Neutral fertility is 21");
            TestRunner.Check(Reproduction.Threshold(1,0.005)==5 && Reproduction.Threshold(1,0.05)==8 &&
                Reproduction.Threshold(1,0.5)==13 && Reproduction.Threshold(1,0.9)==21, "Positive fertility selects earlier milestones");
            TestRunner.Check(Reproduction.Threshold(-1,0.99)==34 && Reproduction.Threshold(-0.5,0.75)==21,
                "Negative fertility can defer reproduction");
            TestRunner.Check(Reproduction.Threshold(0.1,0.5)==21, "Small positive allele is not guaranteed early reproduction");
            TestRunner.Check(Reproduction.Litter(5,0)==1 && Reproduction.Litter(8,0)==2 &&
                Reproduction.Litter(21,0.02)==3 && Reproduction.Litter(21,0.1)==2 && Reproduction.Litter(21,0.5)==1,
                "Litter selection follows length");
            TestRunner.Check(Reproduction.Contribution(21)==8 && Reproduction.Contribution(5)==2 && Reproduction.Contribution(8)==3,
                "21, 5 and 8 allocate the preceding Fibonacci contribution");
            TestRunner.Check(Reproduction.Contribution(13)==5 && Reproduction.Contribution(34)==13 && !Reproduction.ValidContribution(7),
                "Other milestones use exact Fibonacci contributions");
            var legacy = new Genome();
            Array.Resize(ref legacy.Values,(int)Gene.Fertility);
            using (var stream=new MemoryStream())
            {
                var ser=new DataContractJsonSerializer(typeof(Genome));
                ser.WriteObject(stream,legacy);stream.Position=0;
                var restored=(Genome)ser.ReadObject(stream);
                TestRunner.Check(restored.IsValid() && restored[Gene.Fertility]==0,"Historical genome migrates to neutral fertility");
            }
            for(int count=1;count<=3;count++) Family(count);
            MaternalStability();
        }

        private static void MaternalStability()
        {
            var world=new World(20,8,19,null);
            Snake mom=world.Snakes.Single();
            mom.Genes[Gene.Learning]=1;
            mom.MaternalStabilityTicks=89;
            mom.Mood=Affect.Calm;
            mom.RecordAffect(1,null,Gene.Speed,0);
            TestRunner.Check(mom.Learned[(int)Gene.Speed]==0,"Mother cannot learn during stability");
            mom.Genes[Gene.ColorDrift]=1;
            Rgb color=mom.Skin;
            var observe=typeof(Snake).GetMethod("ObserveColor",BindingFlags.Instance|BindingFlags.NonPublic);
            for(int i=0;i<8;i++) observe.Invoke(mom,new object[]{Rgb.FromBytes(230,20,50),0d,1d});
            TestRunner.Check(mom.Skin.Equals(color),"Maternal skin remains stable during the adaptation window");
            mom.AgentToken="fixture";
            mom.Genes[Gene.VisitorArrival]=0;
            using(var stream=new MemoryStream())
            {
                var ser=new DataContractJsonSerializer(typeof(World));
                ser.WriteObject(stream,world);stream.Position=0;world=(World)ser.ReadObject(stream);
            }
            mom=world.Snakes.Single();
            TestRunner.Check(mom.MaternalStabilityTicks==89,"Maternal stability survives checkpoint");
            var grid=ColorGrid.Uniform(20,8,color);
            for(int i=0;i<88;i++) world.Step(grid,0);
            TestRunner.Check(mom.MaternalStable && mom.MaternalStabilityTicks==1,"Maternal period tracks simulation ticks not wall time");
            world.Step(grid,0);
            TestRunner.Check(!mom.MaternalStable,"Maternal period expires");
            mom.Mood=Affect.Calm;mom.RecordAffect(1,null,Gene.Speed,0);
            TestRunner.Check(mom.Learned[(int)Gene.Speed]!=0,"Learning resumes after the period");
            for(int i=0;i<8;i++) observe.Invoke(mom,new object[]{Rgb.FromBytes(230,20,50),0d,1d});
            TestRunner.Check(!mom.Skin.Equals(color),"Color adaptation resumes after the period");
        }

        private static void Family(int count)
        {
            var world=new World(40,8,42,null,24) { IgnoreFullMoonIncubation=true };
            Snake mother=world.Snakes.Single();
            mother.Genes[Gene.Fertility]=0;
            mother.Skin=Rgb.FromBytes(123,44,201);
            mother.Entering=false;
            mother.Body=Enumerable.Range(0,21).Select(i=>new Cell(25-i,3)).ToList();
            mother.LargestLength=21;
            world.EnsureLayers();
            world.PlaceInitialLayers(mother);
            mother.EggLayingThreshold=21;
            var clock=new DateTimeOffset(2026,12,5,4,0,0,TimeSpan.Zero);
            typeof(World).GetField("eggClock",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(world,clock);
            var lay=typeof(World).GetMethod("LayEgg",BindingFlags.Instance|BindingFlags.NonPublic);
            var hatch=typeof(World).GetMethod("Hatch",BindingFlags.Instance|BindingFlags.NonPublic);
            uint seed=0;
            while(Reproduction.Litter(21,new SaverRandom(seed).Next())!=count) seed++;
            BigInteger before=Mass(mother);
            var random=new SaverRandom(seed);
            lay.Invoke(world,new object[]{mother,random});
            Egg egg=world.Eggs[mother.Id];
            TestRunner.Check(egg.LitterSize==count && egg.DueUtcTicks==clock.UtcTicks,"Selected litter and immediate deadline");
            BigInteger reserved=egg.BabyUnits*count;
            TestRunner.Check(Mass(mother)+reserved==before,"Exact mother plus reserved egg mass");
            TestRunner.Check(Mass(mother)==13*LengthArithmetic.One+(8*LengthArithmetic.One)%count,"Mother keeps exact indivisible remainder");
            using(var stream=new MemoryStream())
            {
                var ser=new DataContractJsonSerializer(typeof(World));
                ser.WriteObject(stream,world);stream.Position=0;world=(World)ser.ReadObject(stream);
            }
            mother=world.Snakes.Single();egg=world.Eggs[mother.Id];
            TestRunner.Check(egg.LayingSkin.HasValue && egg.LayingSkin.Value.Equals(mother.Skin),"Egg preserves laying color for orphan birth");
            mother.Skin=Rgb.FromBytes(12,178,231);
            TestRunner.Check(egg.LitterSize==count && egg.ContributionSquares==Reproduction.Contribution(21) &&
                mother.EggLayingThreshold==21 && mother.LaidEggAtLength,"Checkpoint persists entire reproductive choice");
            hatch.Invoke(world,new object[]{mother.Id,egg,mother,random});
            Snake[] babies=world.Snakes.Skip(1).ToArray();
            TestRunner.Check(babies.Length==count && babies.All(s=>Mass(s)==8*LengthArithmetic.One/count),"All siblings have exactly equal physical length");
            TestRunner.Check(babies.All(s=>s.Skin.Equals(mother.Skin) && s.BirthColor.Value.Equals(mother.Skin) && !s.MaternalStable),"All siblings exactly inherit the living mother current color and can adapt");
            TestRunner.Check(mother.MaternalStabilityTicks>=84 && mother.MaternalStabilityTicks<=94,"Mother receives seeded stability near 89 ticks");
            TestRunner.Check(world.Snakes.Select(Mass).Aggregate(BigInteger.Zero,(a,b)=>a+b)==before,"Hatched family conserves exact length");
            TestRunner.Check(babies.SelectMany(s=>s.Body).Distinct().Count()==babies.Sum(s=>s.Body.Count),"Normal arena siblings have separate contiguous bodies");
            TestRunner.Check(babies.All(s=>s.Body.Zip(s.Body.Skip(1),(a,b)=>Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y)).All(d=>d==1)),"Hatch geometry is contiguous");
            TestRunner.Check(world.Eggs.Count==0 && babies.Select(s=>s.Id).Distinct().Count()==count,"Clutch consumed once, unique IDs");
        }
    }
}
