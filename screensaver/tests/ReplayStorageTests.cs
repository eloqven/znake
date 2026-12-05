using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Collections.Generic;

namespace Znake.Tests
{
    internal static class ReplayStorageTests
    {
        private static IEnumerable<string> PhysicalLines(string path)
        {
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var reader=new StreamReader(file))
            {
                string line;while((line=reader.ReadLine())!=null) yield return line;
            }
        }

        internal static void Run()
        {
            string root=Path.Combine(Path.GetTempPath(),"Znake-blocks-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string path=Path.Combine(root,"show.log.jsonl");
                var w=new World(16,12,23,null,8);
                w.StartShow(1,true,true,true);
                w.Snakes.Clear();
                w.FlashFallLanding=true;
                string[] original;
                long checkpoint;
                using(var log=ShowLog.Open(root,World.StepSeconds))
                {
                    log.Start(w,new SaverSettings(),new Rectangle(0,0,128,96),null,Point.Empty);
                    log.Record(w,0,true);
                    for(int i=1;i<=512;i++)
                    {
                        w.Ticks=i;w.ShowSeconds=i*World.StepSeconds;
                        if(i==257) w.FallLandingFlash=new FallFlash {Tick=i,Landings=new List<Cell>{new Cell(3,3)}};
                        else w.FallLandingFlash=null;
                        log.Record(w,i/100.0,false,0.1234);
                    }
                    checkpoint=log.CheckpointOffset();
                    original=ReplayLogBlock.ReadLines(path).ToArray();
                    TestRunner.Check(new FileInfo(path).Length==checkpoint,"Checkpoint offset ends at a fully written block");
                    TestRunner.Check(original.Length==515,"All tick records are present in logical order");
                    TestRunner.Check(PhysicalLines(path).Any(ReplayLogBlock.IsBlock),"Repeated scenes form compressed blocks");
                    TestRunner.Check(new FileInfo(path).Length<original.Sum(s=>(long)Encoding.UTF8.GetByteCount(s)+1)/2,"Compressed log reduces physical bytes");
                    var tail=new Znake.ControlPanel.LogTail(path);
                    TestRunner.Check(tail.Poll() && tail.LatestSnapshot.Tick==512 && tail.StartRecord!=null,"Live preview expands blocks and sees latest tick");
                    for(int i=513;i<=768;i++){w.Ticks=i;w.ShowSeconds=i*World.StepSeconds;log.Record(w,0);}
                }
                using(var resumed=ShowLog.Open(root,World.StepSeconds,checkpointOffset:checkpoint))
                {
                    TestRunner.Check(ReplayLogBlock.ReadLines(path).SequenceEqual(original),"Resume removes only the uncommitted physical suffix");
                    for(int i=513;i<=800;i++){w.Ticks=i;w.ShowSeconds=i*World.StepSeconds;resumed.Record(w,0);}
                    w.ShowComplete=true;resumed.Record(w,0);
                }
                var all=ReplayLogBlock.ReadLines(path).ToArray();
                TestRunner.Check(all.Length==804 && all.Last().Contains("\"type\":\"complete\""),"Resume retains all committed ticks and one completion");
                TestRunner.Check(all.Take(original.Length).SequenceEqual(original),"Committed logical records are byte-identical");
                var frames=Znake.Replay.Program.FrameScenes(Znake.Replay.Program.ReadLog(path,true),0).ToArray();
                TestRunner.Check(frames.Length==801 && frames.Select(f=>f.Tick).SequenceEqual(Enumerable.Range(0,801).Select(i=>(long)i)),"Strict renderer receives every logical tick once");
                TestRunner.Check(frames[257].FallFlash!=null && frames[257].FallFlash.Landings.Single().Equals(new Cell(3,3)) && frames[258].FallFlash==null,"Compressed snapshots preserve exact-tick fall overlays");
                TestRunner.Check(frames[512].Night==0.1234 && frames[512].MovesPerSecond==5.12,"Compression preserves numeric HUD and night values");
                string sample=File.ReadLines(path).First(ReplayLogBlock.IsBlock);
                var decoded=ReplayLogBlock.Expand(sample).ToArray();
                byte[] raw=Encoding.UTF8.GetBytes(String.Join("\n",decoded)+"\n");
                TestRunner.Check(ReplayLogBlock.Expand(ReplayLogBlock.Encode(raw,decoded.Length)).SequenceEqual(decoded),"Block codec round trips each JSON line exactly");
                bool refused=false;
                int at=sample.IndexOf("\"sha256\":\"")+10;
                string bad=sample.Substring(0,at)+(sample[at]=='A'?'B':'A')+sample.Substring(at+1);
                try { ReplayLogBlock.Expand(bad).ToArray(); } catch(InvalidDataException){refused=true;}
                TestRunner.Check(refused,"Corrupt compressed block fails closed");
                TestRunner.Check(ReplayLogBlock.Expand(original[1]).Single()==original[1],"Legacy raw JSONL remains readable");
            }
            finally {Directory.Delete(root,true);}
        }
    }
}
