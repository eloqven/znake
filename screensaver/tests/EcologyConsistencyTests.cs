using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace Znake.Tests
{
    internal static class EcologyConsistencyTests
    {
        private static World Arena()
        {
            var w = new World(14,12,42,null,24) { BrowserBerryRules=new BrowserBerryOptions() };
            w.RemoveAllSnakes();
            return w;
        }
        private static Vine Empty(World w, Cell head, Cell tail)
        {
            var v=new Vine(w.NewId(),new Genome(),Rgb.StartingGreen)
                { LastSquare1=head, LastSquare2=tail, Inactive=true };
            w.Vines.Add(v);return v;
        }
        private static uint Seed()
        {
            uint seed=0;
            while(true)
            {
                var rng=new SaverRandom(seed);
                if(rng.Next()<1.0/987 && rng.Next()>=1.0/987) return seed;
                seed++;
            }
        }
        private static World RoundTrip(World w)
        {
            using(var stream=new MemoryStream())
            {
                var s=new DataContractJsonSerializer(typeof(World));
                s.WriteObject(stream,w);stream.Position=0;return (World)s.ReadObject(stream);
            }
        }
        internal static void Run()
        {
            var w=Arena();
            var first=Empty(w,new Cell(4,3),new Cell(3,3));
            var second=Empty(w,new Cell(9,3),new Cell(8,3));
            w.Fruits.Add(new Fruit(w.NewId(),first,new Cell(4,4),60));
            uint seed=Seed(); w.RandomState=seed;
            var expected=new SaverRandom(seed);expected.Next();expected.Next();
            Ecology.Advance(w,World.StepSeconds,0);
            TestRunner.Check(w.Snakes.Count==1 && !first.LastSquare1.HasValue && second.LastSquare1.HasValue,
                "Empty vines have separate rolls; successful birth consumes only its footprint");
            TestRunner.Check(w.RandomState==expected.State && w.Fruits.Single().VineId==first.Id,
                "Ecology advances the persisted RNG and retains surviving fruit owner");
            var born=w.Snakes.Single();
            TestRunner.Check(born.Heading==0 && born.Body[0].Equals(new Cell(4,3)) &&
                born.Body[1].Equals(new Cell(3,3)),"Reborn head faces away from neck");
            w=RoundTrip(w); w.RandomState=seed;
            Ecology.Advance(w,World.StepSeconds,0);
            TestRunner.Check(w.Snakes.Count==2 && w.Snakes.Select(s=>s.Body[0]).Distinct().Count()==2,
                "Consumed footprint remains consumed after serialization");
            w.RandomState=seed;
            Ecology.Advance(w,World.StepSeconds,0);
            TestRunner.Check(w.Snakes.Count==2 && w.RandomState==seed,"No repeats or random draws from spent footprints");

            w=Arena();Empty(w,new Cell(5,3),new Cell(11,10));w.RandomState=seed;
            Ecology.Advance(w,World.StepSeconds,0);
            born=w.Snakes.Single();
            TestRunner.Check(w.BoardDistance(born.Body[0],born.Body[1])==1 &&
                w.Contains(born.Body[0]) && w.Contains(born.Body[1]),"Disconnected old footprint repairs to an adjacent pair");
            w=Arena();Empty(w,new Cell(0,3),new Cell(13,3));w.RandomState=seed;
            Ecology.Advance(w,World.StepSeconds,0);born=w.Snakes.Single();
            TestRunner.Check(born.Body[1].Equals(new Cell(13,3)) && born.Heading==0,"Wrapped rebirth has correct heading");

            w=new World(14,12,42,null,24);w.StartShow(1,true,true,true);
            var founder=w.Snakes[0];w.Snakes.Clear();
            w.Eggs=new Dictionary<long,Egg>{{founder.Id,new Egg{Parent=SpeciesTemplate.FromSnake(founder),
                Position=new Cell(2,2),DueUtcTicks=new DateTime(2026,12,6,0,0,0,DateTimeKind.Utc).Ticks}}};
            Empty(w,new Cell(5,3),new Cell(4,3));w.RandomState=seed;
            w.Step(ColorGrid.Uniform(14,12,Rgb.StartingGreen),0,new DateTimeOffset(2026,12,5,6,0,0,TimeSpan.Zero));
            TestRunner.Check(w.RandomState!=seed && w.Snakes.Count==1 && w.Eggs.Count==1,
                "Egg-only world can advance ecology lottery and rebirth before moon");

            var a=Arena();var b=Arena();
            a.VineShrinkRate=0;b.VineShrinkRate=1;
            foreach(var arena in new[]{a,b})
            {
                var v=new Vine(arena.NewId(),new Genome(),Rgb.StartingGreen){NextFruitIn=100};
                v.Squares.Add(new VineSquare(new Cell(4,4),v.FruitColor,10));
                v.Squares.Add(new VineSquare(new Cell(5,4),v.FruitColor,10));
                arena.Vines.Add(v);
            }
            Ecology.Advance(b,1,0);Ecology.Advance(a,1,0);
            TestRunner.Near(a.Vines.Single().Nutrition,20,0,"Zero shrink is isolated per world");
            TestRunner.Near(b.Vines.Single().Nutrition,19.9,1e-10,"Another world still shrinks normally");
            TestRunner.Check(RoundTrip(a).VineShrinkRate==0,"Zero rate survives serialization");
            TestRunner.Near(BrowserBerryAi.CombineCollisionRisk(0.505,0.505),0.754975,1e-12,
                "Combined foreign collision risk matches independent lotteries");
        }
    }
}
