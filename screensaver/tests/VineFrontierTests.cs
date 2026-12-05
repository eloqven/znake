using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace Znake.Tests
{
    internal static class VineFrontierTests
    {
        internal static void Run()
        {
            InteriorBeforeExterior();
            FrontierMovesOutward();
            GerminationAndCheckpoint();
            MixedAndExpiredFruit();
            BoundaryAndForeignTerritory();
        }

        private static World Arena()
        {
            var w=new World(14,10,101,null,24) { VineShrinkRate=0 };
            w.Snakes.Clear();
            w.ArenaCleared=true;
            return w;
        }
        private static Vine Stem(World w, params Cell[] cells)
        {
            var v=new Vine(w.NewId(),new Genome(),Rgb.StartingGreen){NextFruitIn=1000};
            foreach(Cell p in cells) v.Squares.Add(new VineSquare(p,v.FruitColor,20));
            w.Vines.Add(v);return v;
        }
        private static Fruit FruitAt(World w,Vine v,int x,int y,double life=100)
        {
            var fruit=new Fruit(w.NewId(),v,new Cell(x,y),life);
            w.Fruits.Add(fruit);return fruit;
        }
        private static void Produce(World w,Vine v)
        {
            v.NextFruitIn=0;
            Ecology.Advance(w,World.StepSeconds,0);
        }
        private static void InteriorBeforeExterior()
        {
            var w=Arena(); var v=Stem(w,new Cell(4,4),new Cell(5,4));
            Produce(w,v);
            TestRunner.Check(w.Fruits.Single().Position.Equals(new Cell(4,4)),"Fruit fills the vine first");
            Produce(w,v);
            TestRunner.Check(w.Fruits.Count==2 && w.Fruits.Any(f=>f.Position.Equals(new Cell(5,4))),"Second fruit fills remaining tissue");
            double before=v.Nutrition;
            Produce(w,v);
            TestRunner.Check(w.Fruits.Count==3 && !v.Squares.Any(s=>s.Position.Equals(w.Fruits.Last().Position)),"Saturated vine puts fruit outside its tissue");
            TestRunner.Near(v.Nutrition,before-1,1e-10,"Exterior fruit has the same nutrient cost");
        }
        private static void FrontierMovesOutward()
        {
            var w=Arena(); var v=Stem(w,new Cell(4,4),new Cell(5,4));
            foreach(Cell p in new[]{new Cell(4,4),new Cell(5,4),new Cell(3,4),new Cell(6,4),
                new Cell(4,3),new Cell(5,3),new Cell(4,5),new Cell(5,5)}) FruitAt(w,v,p.X,p.Y);
            uint rng=w.RandomState;
            Produce(w,v);
            Cell tip=w.Fruits.Last().Position;
            TestRunner.Check(v.Squares.All(s=>Math.Abs(s.Position.X-tip.X)+Math.Abs(s.Position.Y-tip.Y)>=2),
                "Surviving first-ring fruit can extend into a second ring");
            TestRunner.Check(w.RandomState==rng,"Frontier placement consumes no RNG");
            // If a first-ring fruit is eaten, it is replenished before advancing again.
            w.Fruits.RemoveAll(f=>f.Position.Equals(new Cell(6,4)));
            w.Fruits.Remove(w.Fruits.Last()); // prevent a new cluster from germinating during this isolated check
            Produce(w,v);
            TestRunner.Check(w.Fruits.Last().Position.Equals(new Cell(6,4)),"An eaten frontier fruit is replaced before advancing farther");
        }
        private static void GerminationAndCheckpoint()
        {
            var w=Arena();var v=Stem(w,new Cell(4,4),new Cell(5,4));
            FruitAt(w,v,5,3); Fruit middle=FruitAt(w,v,6,3); FruitAt(w,v,7,3);
            // 5,3 is outside but next to original tissue; 6,3 has two exterior neighbors.
            double before=v.Nutrition+w.Fruits.Count;
            Ecology.Advance(w,World.StepSeconds,0);
            TestRunner.Check(v.Squares.Count==3 && v.Squares.Any(s=>s.Position.Equals(middle.Position)),
                "Two orthogonal exterior fruit neighbors germinate the exact middle cell");
            TestRunner.Check(!w.Fruits.Contains(middle) && w.Fruits.Count==2,"Germination converts the central fruit and keeps supporting fruit");
            TestRunner.Near(v.Nutrition+w.Fruits.Count,before,1e-10,"Germination conserves invested nutrients");
            using(var stream=new MemoryStream())
            {
                var serializer=new DataContractJsonSerializer(typeof(World));
                serializer.WriteObject(stream,w);stream.Position=0;w=(World)serializer.ReadObject(stream);
            }
            v=w.Vines.Single();
            TestRunner.Check(v.Squares.Any(s=>s.Position.Equals(new Cell(6,3)) && s.Nutrients==1 && s.Peak==1) &&
                w.Fruits.Count==2 && w.Fruits.All(f=>f.VineId==v.Id),"Checkpoint preserves new tissue and fruit ownership");
            Ecology.Advance(w,World.StepSeconds,0);
            TestRunner.Check(v.Squares.Count==3,"Supporting fruit cannot count the newly formed vine square");
        }
        private static void MixedAndExpiredFruit()
        {
            var w=Arena();var a=Stem(w,new Cell(2,2),new Cell(3,2));var b=Stem(w,new Cell(9,8),new Cell(10,8));
            FruitAt(w,a,5,5);FruitAt(w,a,4,5);FruitAt(w,b,6,5);
            FruitAt(w,a,5,4,0.01);
            Ecology.Advance(w,World.StepSeconds,0);
            TestRunner.Check(a.Squares.Count==2 && b.Squares.Count==2 && w.Fruits.Count==3,"Expired fruit and other vine fruit cannot support germination");
            FruitAt(w,a,5,6);
            Ecology.Advance(w,World.StepSeconds,0);
            TestRunner.Check(a.Squares.Any(s=>s.Position.Equals(new Cell(5,5))),"Two living neighbors of the same vine suffice");
        }
        private static void BoundaryAndForeignTerritory()
        {
            var w=Arena();var a=Stem(w,new Cell(0,0),new Cell(1,0));var b=Stem(w,new Cell(2,0),new Cell(2,1));
            FruitAt(w,a,0,0);FruitAt(w,a,1,0);
            Produce(w,a);
            TestRunner.Check(w.Contains(w.Fruits.Last().Position) && !b.Squares.Any(s=>s.Position.Equals(w.Fruits.Last().Position)),
                "Fruit frontier respects board boundaries and does not claim another vine's tissue");
        }
    }
}
