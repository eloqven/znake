using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Znake.Replay;

namespace Znake.Tests
{
    internal static class FramePlaybackTests
    {
        private static Record Scene(long tick, bool final = false)
        { return new Record { Type = final ? "complete" : "snapshot", Tick = tick, Complete = final }; }
        private static List<long> Sequence(string text, long initial, int steps)
        {
            var ratio = FrameRatio.Parse(text);
            var records = Enumerable.Range(0,steps+1).Select(i=>Scene(initial+i,i==steps));
            var result = new List<long>();
            long written = Znake.Replay.Program.FrameTimeline(Znake.Replay.Program.FrameScenes(records,initial),initial,ratio,
                (scene,copies)=> { for(long i=0;i<copies;i++) result.Add(scene.Tick); });
            TestRunner.Check(written == result.Count && written == ratio.FrameCount(steps),"Exact frame count "+text);
            for(int i=0;i<result.Count;i++)
                TestRunner.Check(result[i] == initial+ratio.TickAt(i,steps),"Frame mapping "+text+" "+i);
            return result;
        }
        internal static void Run()
        {
            TestRunner.Check(Sequence("1",0,3).SequenceEqual(new long[]{0,1,2,3}),"One tick/frame");
            TestRunner.Check(Sequence("0.5",10,3).SequenceEqual(new long[]{10,10,11,11,12,12,13}),"Half tick/frame");
            TestRunner.Check(Sequence("2",0,3).SequenceEqual(new long[]{0,2,3}),"Two ticks/frame retains final");
            TestRunner.Check(Sequence("2",0,4).SequenceEqual(new long[]{0,2,4}),"Exact endpoint not duplicated");
            var slow=Sequence("1/60",0,2);
            TestRunner.Check(slow.Count==121 && slow[59]==0 && slow[60]==1 && slow[119]==1 && slow[120]==2,"Rational 1/60 exact");
            TestRunner.Check(Sequence("1.5",0,0).SequenceEqual(new long[]{0}),"Zero-step final state");
            TestRunner.Check(FrameRatio.Parse("0.125").ToString()=="1/8","Exact decimal canonicalization");
            TestRunner.Check(FrameRatio.Parse("1e-320").ToString().StartsWith("1/"),"Small ratio without UI cap");
            TestRunner.Check(FrameRatio.Parse(FrameRatio.Parse("1e-320").ToString()).Value>0,"Small canonical ratio round trip");
            foreach(string text in new[]{"0","-1","NaN","Infinity","1/0","1/-2","1/2/3"})
            {
                bool bad=false;try{FrameRatio.Parse(text);}catch(FormatException){bad=true;}
                TestRunner.Check(bad,"Reject invalid ratio "+text);
            }
            bool sparse=false;try{Znake.Replay.Program.FrameScenes(new[]{Scene(0),Scene(2)},0).ToList();}
            catch(InvalidDataException){sparse=true;}
            TestRunner.Check(sparse,"Reject sparse frame-relative recording");
            var flash = new FallFlash { Tick=1 };
            var duplicate=Znake.Replay.Program.FrameScenes(new[]{Scene(0),new Record{Type="fall",Tick=1,FallFlash=flash},
                Scene(1,true),Scene(1),Scene(2,true)},0).ToList();
            TestRunner.Check(duplicate.Count==3 && duplicate[1].FallFlash==flash && duplicate[2].FallFlash==null,
                "Resume duplicate tick retains tick-timed overlay only at its tick");
            var resumed=Znake.Replay.Program.FrameScenes(new[]{Scene(0),Scene(1,true),Scene(2,true)},0).ToList();
            TestRunner.Check(!resumed[1].Complete && resumed[2].Complete,"Only the final resumed scene is complete");
            var settings=new Znake.ControlPanel.AppSettings();
            TestRunner.Check(settings.RenderFps==30 && settings.TicksPerFrame=="1","New timeline defaults");
            string folder=Path.Combine(Path.GetTempPath(),"znake-timeline-settings-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try{
                File.WriteAllText(Path.Combine(folder,"settings.json"),"{\"renderFps\":12.5,\"playbackSpeed\":13}");
                settings=Znake.ControlPanel.AppSettings.Load(folder);
                TestRunner.Check(settings.RenderFps==30 && settings.TicksPerFrame=="1" && settings.RenderTimelineVersion==2,"Explicit legacy migration");
                settings.RenderFps=48;settings.TicksPerFrame="1/60";settings.Save(folder);
                settings=Znake.ControlPanel.AppSettings.Load(folder);
                TestRunner.Check(settings.RenderFps==48 && settings.TicksPerFrame=="1/60","Independent FPS and ratio persistence");
            }finally{Directory.Delete(folder,true);}
        }
    }
}
