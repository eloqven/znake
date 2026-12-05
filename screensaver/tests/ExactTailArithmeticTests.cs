using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;

namespace Znake.Tests
{
    internal static class ExactTailArithmeticTests
    {
        static World Make(double fraction)
        {
            var w=new World(1200,12,42,null,8);
            var s=w.Snakes[0];s.Body=new List<Cell>{new Cell(3,5),new Cell(2,5),new Cell(1,5)};
            s.LayerOrder=null;w.NextLayerOrder=0;s.RecentPath=new List<Cell>(s.Body);
            s.LargestLength=Math.Max(s.LargestLength,3);s.Entering=false;s.Exiting=false;
            s.SetTailFraction(fraction);return w;
        }
        static void Grow(Snake s,double amount)
        {
            s.Body.Insert(0,new Cell(s.Body[0].X+1,5));s.GrowAfterMove(amount);
            s.LargestLength=Math.Max(s.LargestLength,s.Body.Count);
        }
        static BigInteger Mass(Snake s)
        {return s.Body.Count==0?BigInteger.Zero:(s.Body.Count-1)*LengthArithmetic.One+s.TailUnits;}
        static World Reload(World w,string folder)
        {
            Directory.CreateDirectory(folder);
            using(var store=StateStore.Open(folder)){
                store.Save(w,new DateTime(2026,12,1,0,0,0,DateTimeKind.Utc));
                return store.Load(new DateTime(2026,12,1,0,0,0,DateTimeKind.Utc),false,false);
            }
        }
        static void Monotonic(bool growth,string folder)
        {
            var direct=Make(growth?0.1:1);var resumed=Make(growth?0.1:1);
            int steps=growth?900:1000;
            Action<Snake> step=growth?(Action<Snake>)(s=>Grow(s,0.001)):(s=>s.ShrinkTail(0.001));
            for(int i=0;i<steps;i++){
                step(direct.Snakes[0]);step(resumed.Snakes[0]);
                if(i==steps/2-1){
                    var before=resumed.Snakes[0].TailUnits;
                    resumed=Reload(resumed,folder);
                    TestRunner.Check(resumed.Snakes[0].TailUnits==before,"Midway exact fraction persists "+growth);
                }
            }
            var a=direct.Snakes[0];var b=resumed.Snakes[0];
            TestRunner.Check(a.Body.Count==(growth?3:2) && !a.PartialTail.HasValue && a.TailUnits==LengthArithmetic.One,"Monotonic exact boundary "+growth);
            TestRunner.Check(a.Body.SequenceEqual(b.Body) && a.TailUnits==b.TailUnits && a.PartialTail==b.PartialTail && direct.RandomState==resumed.RandomState,
                "Interrupted sequence equals uninterrupted "+growth);
            Cell ghost=new Cell(a.Body.Last().X-1,5);
            TestRunner.Check(!direct.IsOccupied(ghost) && !resumed.IsOccupied(ghost) &&
                a.Body.All(direct.IsOccupied),"No ghost collision cell at integer boundary "+growth);
        }
        [DataContract] sealed class V2
        {
            [DataMember(Name="version")] public int Version=2;
            [DataMember(Name="savedUtcTicks")] public long SavedUtcTicks;
            [DataMember(Name="world")] public World World;
        }
        static void LegacyV2(string folder)
        {
            Directory.CreateDirectory(folder);
            var w=Make(0.35);w.Snakes[0].QueueFruitGrowth(2.15);
            string path=Path.Combine(folder,"world.json");
            var now=new DateTime(2026,12,1,0,0,0,DateTimeKind.Utc);
            JsonFiles.Write(path,null,new V2{SavedUtcTicks=now.Ticks,World=w},false);
            string old=Regex.Replace(File.ReadAllText(path),",?\"(?:tailUnits|partialUnits)\":\"[0-9]+\"(?=,|})","");
            // The fields are ordered by DataMember name, so removal leaves valid JSON.
            File.WriteAllText(path,old);
            using(var store=StateStore.Open(folder)){
                var migrated=store.Load(now,false,false);var s=migrated.Snakes[0];
                TestRunner.Check(s.TailUnits==LengthArithmetic.Units(0.35) && s.FruitGrowthAwards[0].WholeSquares==2 &&
                    s.FruitGrowthAwards[0].PartialSquare==0.15,"v2 imports displayed remainder and queued award");
                TestRunner.Check(File.ReadAllText(path)==old,"v2 load leaves original checkpoint bytes");
                store.Save(migrated,now);
                TestRunner.Check(File.ReadAllText(path).Contains("\"version\":3") && File.ReadAllText(Path.Combine(folder,"world.previous.json"))==old,
                    "v3 save retains original v2 backup");
                TestRunner.Check(store.Load(now,false,false).Snakes[0].TailUnits==s.TailUnits,"v3 exact state reload");
            }
        }
        static void ExactSplit(string folder)
        {
            foreach(bool browser in new[]{false,true}){
                var w=Make(1);var p=w.Snakes[0];
                p.Body=new List<Cell>{new Cell(7,4),new Cell(6,4),new Cell(5,4),new Cell(4,4),new Cell(3,4)};
                p.RecentPath=new List<Cell>(p.Body);p.LargestLength=5;
                p.ShrinkTail(Double.Epsilon); // projection rounds near one, exact deficit persists
                var before=Mass(p);
                w=Reload(w,Path.Combine(folder,browser.ToString()));p=w.Snakes[0];
                TestRunner.Check(Mass(p)==before,"Near-one exact remainder survives checkpoint");
                typeof(World).GetMethod("SplitTail",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(w,new object[]{p,2,0.0,browser});
                TestRunner.Check(w.Snakes.Aggregate(BigInteger.Zero,(sum,s)=>sum+Mass(s))==before,"Split conserves exact subnormal deficit "+browser);
            }
        }
        internal static void Run()
        {
            string root=Path.Combine(Path.GetTempPath(),"znake-exact-tail-"+Guid.NewGuid().ToString("N"));
            try{
                Monotonic(true,Path.Combine(root,"grow"));Monotonic(false,Path.Combine(root,"shrink"));
                var s=Make(1).Snakes[0];Grow(s,1e-20);
                TestRunner.Check(s.Body.Count==4 && s.TailUnits==LengthArithmetic.Units(1e-20),"Explicit tiny award remains physical");
                s.ShrinkTail(1e-20);TestRunner.Check(s.Body.Count==3 && !s.PartialTail.HasValue,"Tiny award exactly removable");
                Grow(s,Double.Epsilon);
                TestRunner.Check(s.Body.Count==4 && s.TailFraction>0 && s.TailUnits==LengthArithmetic.Units(Double.Epsilon),"Minimum positive double remains mass");
                s.EatTail(0);TestRunner.Check(s.Body.Count==3 && !s.PartialTail.HasValue,"Consumption uses exact mass");
                s.ShrinkTail(Double.Epsilon);
                TestRunner.Check(s.Body.Count==3 && s.PartialTail.HasValue && s.TailUnits<LengthArithmetic.One,"Explicit deficit below display resolution remains");
                Grow(s,Double.Epsilon);TestRunner.Check(s.Body.Count==3 && !s.PartialTail.HasValue,"Exact restoration from below");
                s=Make(0.1).Snakes[0];
                for(int i=0;i<5000;i++){Grow(s,0.001);s.ShrinkTail(0.001);}
                TestRunner.Check(s.Body.Count==3 && s.TailUnits==LengthArithmetic.Units(0.1),"Alternating exact arithmetic");
                s=Make(0.9).Snakes[0];Grow(s,0.09999999999999999);
                TestRunner.Check(s.Body.Count==3 && s.PartialTail.HasValue && s.TailUnits<LengthArithmetic.One,"Just below boundary");
                s=Make(0.9).Snakes[0];Grow(s,0.10000000000000002);
                TestRunner.Check(s.Body.Count==4 && s.TailUnits>0,"Just above boundary");
                TestRunner.Check(LengthArithmetic.Units(0.1+0.2)!=LengthArithmetic.Units(0.3),"Computed double distinct from literal decimal");
                var award=new FruitGrowthAward(1.35);
                TestRunner.Check(award.TakeUnits()==LengthArithmetic.One && award.TakeUnits()==LengthArithmetic.Units(0.35) && !award.HasSquares,"Whole and fractional queued award exact");
                award=new FruitGrowthAward(Double.MaxValue);BigInteger big=award.WholeSquares;
                TestRunner.Check(big==new BigInteger(Double.MaxValue) && award.TakeUnits()==LengthArithmetic.One && award.WholeSquares==big-1,"Maximum finite integer gene exact");
                var tiny=Make(1);Grow(tiny.Snakes[0],Double.Epsilon);
                tiny.Snakes[0].QueueFruitGrowth(Double.Epsilon);
                var tinyUnits=tiny.Snakes[0].TailUnits;
                tiny=Reload(tiny,Path.Combine(root,"subnormal"));
                TestRunner.Check(tiny.Snakes[0].TailUnits==tinyUnits && tiny.Snakes[0].TailFraction==Double.Epsilon &&
                    tiny.Snakes[0].FruitGrowthAwards[0].TakeUnits()==LengthArithmetic.Units(Double.Epsilon),
                    "Subnormal tail and queued award survive exact checkpoint");
                LegacyV2(Path.Combine(root,"v2"));ExactSplit(Path.Combine(root,"split"));
            }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
        }
    }
}
