using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace Znake.Tests
{
    internal static class FractionalTailTests
    {
        static Snake Make(int n,double fraction=1)
        {
            var s=new Snake(1,true,new Genome(),Rgb.FromBytes(30,180,90),
                Enumerable.Range(0,n).Select(i=>new Cell(10-i,8)).ToList(),0);
            s.LayerOrder=Enumerable.Range(1,n).Select(i=>(long)i).ToList();
            s.SetTailFraction(fraction);return s;
        }
        static void Grow(Snake s,double amount)
        {
            s.Body.Insert(0,new Cell(s.Body[0].X+1,s.Body[0].Y));
            s.LayerOrder.Insert(0,s.LayerOrder.Max()+1);s.GrowAfterMove(amount);
        }
        static void Canonical(Snake s,string scenario)
        {
            TestRunner.Check(s.Body.Count==s.LayerOrder.Count && s.SegmentOpacities==null,scenario+" layers");
            for(int i=0;i<s.Body.Count;i++)
                TestRunner.Near(s.RenderOpacityAt(i,0.12),i==s.Body.Count-1?s.TailFraction:1,0,scenario+" opacity");
        }
        internal static void Run()
        {
            var s=Make(3,0.35);Grow(s,0.2);
            TestRunner.Check(s.Body.Count==3,"35+20 does not allocate another cell");
            TestRunner.Near(s.TailFraction,0.55,1e-12,"35+20 tail mass");Canonical(s,"growth");
            s=Make(3,0.9);Grow(s,0.11);
            TestRunner.Check(s.Body.Count==4,"90+11 creates one extra cell");
            TestRunner.Near(s.TailFraction,0.01,1e-12,"90+11 overflow");Canonical(s,"overflow");
            s=Make(3,0.9);Grow(s,0.1);
            TestRunner.Check(s.Body.Count==3 && !s.PartialTail.HasValue,"Exact boundary becomes full");
            s=Make(3,0.9999999999999);Grow(s,0.0000000000001);
            TestRunner.Check(s.Body.Count==3 && !s.PartialTail.HasValue,"Near-integer input does not create a ghost cell");
            s=Make(3);s.ShrinkTail(0.2);
            TestRunner.Near(s.TailFraction,0.8,1e-12,"100-20 tail");
            s=Make(3,0.2);s.ShrinkTail(0.2);
            TestRunner.Check(s.Body.Count==2 && s.TailFraction==1,"20-20 removes tail");
            s=Make(3,0.2);s.ShrinkTail(0.3);
            TestRunner.Check(s.Body.Count==2,"20-30 removes one cell");
            TestRunner.Near(s.TailFraction,0.9,1e-12,"20-30 borrows from preceding tail");Canonical(s,"shrink");
            s=Make(5,0.2);s.ShrinkTail(2.4);
            TestRunner.Near(s.LengthMass,1.8,1e-12,"Multi-cell shrink");Canonical(s,"multi-cell shrink");
            s=Make(1,0.2);s.ShrinkTail(0.2);
            TestRunner.Check(s.Body.Count==0 && s.LengthMass==0 && s.LayerOrder.Count==0,"Zero length retains existing death policy");
            s=Make(3);Grow(s,1e-20);
            TestRunner.Check(s.Body.Count==4 && s.TailFraction==1e-20,"Tiny legitimate overflow is not rounded away");
            Grow(s,1);
            TestRunner.Check(s.Body.Count==5 && s.TailFraction==1e-20,"Whole growth preserves sub-ULP tail mass exactly");
            s.ShrinkTail(1);
            TestRunner.Check(s.Body.Count==4 && s.TailFraction==1e-20,"Whole shrink preserves sub-ULP tail mass exactly");
            s=Make(3);
            for(int i=0;i<100;i++){Grow(s,0.1);s.ShrinkTail(0.1);}
            TestRunner.Near(s.LengthMass,3,1e-12,"Repeated fractional operations conserve mass");Canonical(s,"repeat");
            Split(false);Split(true);Migration();PixelCheck();
        }
        static void Split(bool browser)
        {
            var w=new World(14,12,42,null,24);var parent=w.Snakes[0];parent.Entering=false;
            parent.Body=new List<Cell>{new Cell(4,4),new Cell(4,5),new Cell(5,5),new Cell(5,4),new Cell(6,4)};
            parent.LayerOrder=null;parent.Heading=3;parent.SetTailFraction(0.2);
            double before=parent.LengthMass;
            w.Manual=new ManualSteering{Heading=0,SnakeId=parent.Id};
            TestRunner.Check(w.BiteTail(0,browser),"Fractional split triggered");
            TestRunner.Near(w.Snakes.Sum(x=>x.LengthMass),before,1e-12,"Split conserves mass "+browser);
            foreach(var snake in w.Snakes)
                for(int i=0;i<snake.Body.Count-1;i++)
                    TestRunner.Near(snake.RenderOpacityAt(i,0),1,0,"Split interior is full");
        }
        [DataContract]
        sealed class OldCheckpoint
        {
            [DataMember(Name="version")] public int Version=1;
            [DataMember(Name="savedUtcTicks")] public long SavedUtcTicks;
            [DataMember(Name="world")] public World World;
        }
        static void Migration()
        {
            string folder=Path.Combine(Path.GetTempPath(),"znake-fractional-migration-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try{
                var w=new World(14,12,42,null,24);var s=w.Snakes[0];s.Entering=false;
                s.Body=new List<Cell>{new Cell(8,8),new Cell(7,8),new Cell(6,8),new Cell(5,8)};
                s.RecentPath=new List<Cell>(s.Body);s.RecentPath.Reverse();s.LargestLength=Math.Max(s.LargestLength,4);
                s.LayerOrder=null;w.NextLayerOrder=0;w.EnsureLayers();
                s.SegmentOpacities=new List<double?>{null,0.35,0.2,null};s.SplitHeadOpacity=0.63;s.SplitTailOpacity=0.5;
                s.Genes[Gene.FruitGrowthOpacity]=2.35;s.QueueFruitGrowth(2.35);
                var now=DateTime.UtcNow;var path=Path.Combine(folder,"world.json");
                JsonFiles.Write(path,null,new OldCheckpoint{SavedUtcTicks=now.Ticks,World=w},false);
                string original=File.ReadAllText(path);
                using(var store=StateStore.Open(folder)){
                    var migrated=store.Load(now,false,false);var m=migrated.Snakes[0];
                    TestRunner.Near(m.LengthMass,2.55,1e-12,"Legacy mass excludes ambiguous styling");
                    TestRunner.Check(m.Body.Count==3 && m.LegacyTail.Body.Count==4 && m.LegacyTail.Opacities[1]==0.35 &&
                        m.LegacyTail.SplitHead==0.63 && m.LegacyTail.SplitTail==0.5,"Legacy geometry and ambiguous opacity archived");
                    TestRunner.Check(m.Genes[Gene.FruitGrowthOpacity]==2.35 && m.FruitGrowthAwards[0].WholeSquares==2 &&
                        m.SegmentOpacities==null && !m.SplitHeadOpacity.HasValue,"Legacy genes and queued awards retained");
                    TestRunner.Check(File.ReadAllText(path)==original,"Migration read leaves historical file untouched");
                    Canonical(m,"legacy migrated");
                    store.Save(migrated,now);
                    var again=store.Load(now,false,false).Snakes[0];
                    TestRunner.Near(again.LengthMass,2.55,1e-12,"Version 2 round-trip is idempotent");
                    TestRunner.Check(again.LegacyTail.Opacities[2]==0.2 && File.ReadAllText(Path.Combine(folder,"world.previous.json"))==original,
                        "Original version 1 retained as backup and legacy provenance");
                }
            }finally{Directory.Delete(folder,true);}
        }
        static void PixelCheck()
        {
            var w=new World(12,12,42,null,24);w.StartShow(1,true,true,false);
            var s=w.Snakes[0];s.Body=new List<Cell>{new Cell(9,8),new Cell(8,8),new Cell(7,8),new Cell(6,8)};
            s.Skin=Rgb.FromBytes(30,180,90);s.Heading=0;s.SetTailFraction(0.35);s.SaturatedFor=s.TailDwell(0,false);
            Color expected=s.Skin.ToColor(1);string evidence=Environment.GetEnvironmentVariable("ZNAKE_FRACTIONAL_SCREENSHOTS");
            using(var bmp=new Bitmap(288,288))
            using(var g=Graphics.FromImage(bmp)){
                ScreenOverlay.DrawBodies(g,w,0,24,Point.Empty);
                TestRunner.Check(bmp.GetPixel(8*24+12,8*24+12).ToArgb()==expected.ToArgb() &&
                    bmp.GetPixel(7*24+12,8*24+12).ToArgb()==expected.ToArgb(),"Screensaver: interior fills identical and opaque");
                TestRunner.Near(bmp.GetPixel(6*24+12,8*24+12).A,89,1,"Screensaver: partial tail pixel");
                if(!String.IsNullOrEmpty(evidence))bmp.Save(Path.Combine(evidence,"standard-bodies.png"));
                g.Clear(Color.Transparent);BrowserSnakeSkin.Draw(g,w,0,24,Point.Empty);
                TestRunner.Check(bmp.GetPixel(8*24+12,8*24+12).ToArgb()==expected.ToArgb() &&
                    bmp.GetPixel(7*24+12,8*24+12).ToArgb()==expected.ToArgb(),"Widget browser skin: interior fills identical and opaque");
                TestRunner.Near(bmp.GetPixel(6*24+12,8*24+12).A,89,1,"Widget: partial tail pixel");
                if(!String.IsNullOrEmpty(evidence))bmp.Save(Path.Combine(evidence,"browser-bodies.png"));
            }
            string folder=Path.Combine(Path.GetTempPath(),"znake-fractional-log-"+Guid.NewGuid().ToString("N"));
            try{
                using(var log=ShowLog.Open(folder,World.StepSeconds)){
                    log.Start(w,new SaverSettings(),new Rectangle(0,0,288,288),null,Point.Empty);log.Record(w,0,true);
                }
                var tail=new Znake.ControlPanel.LogTail(Path.Combine(folder,"show.log.jsonl"));tail.Poll();
                var start=tail.StartRecord;var scene=tail.LatestSnapshot;
                TestRunner.Check(scene.Bodies[0].TailFraction==0.35 && scene.Bodies[0].Opacity(1)==1 &&
                    scene.Bodies[0].Opacity(2)==1 && scene.Bodies[0].Opacity(3)==0.35,"ShowLog and replay share canonical fraction");
                using(var bmp=new Bitmap(288,288))
                using(var g=Graphics.FromImage(bmp)){
                    Znake.Replay.Program.DrawScene(g,start,scene);
                    TestRunner.Check(bmp.GetPixel(8*24+12,8*24+12).ToArgb()==expected.ToArgb() &&
                        bmp.GetPixel(7*24+12,8*24+12).ToArgb()==expected.ToArgb(),"Replay: full interior fills");
                    TestRunner.Near(bmp.GetPixel(6*24+12,8*24+12).A,89,1,"Replay: fractional tail fill");
                    if(!String.IsNullOrEmpty(evidence))bmp.Save(Path.Combine(evidence,"replay-bodies.png"));
                }
                using(var renderer=new Znake.ControlPanel.GdiGridRenderer())
                using(var bmp=renderer.RenderToBitmap(new Znake.ControlPanel.GridSceneState{Start=start,Snapshot=scene,
                    Layers=new Znake.ControlPanel.LayerSettings{ShowVision=false}},288,288)){
                    TestRunner.Check(bmp.GetPixel(8*24+12,8*24+12).ToArgb()==expected.ToArgb() &&
                        bmp.GetPixel(7*24+12,8*24+12).ToArgb()==expected.ToArgb(),"Live preview: complete interior fill");
                    TestRunner.Check(bmp.GetPixel(6*24+12,8*24+12).ToArgb()!=expected.ToArgb(),"Live preview: partial tail differs");
                    if(!String.IsNullOrEmpty(evidence))bmp.Save(Path.Combine(evidence,"preview-bodies.png"));
                }
            }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
        }
    }
}
