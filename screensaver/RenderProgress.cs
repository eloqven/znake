using System;
using System.Globalization;

namespace Znake
{
    // One bounded, invariant-culture message per progress sample. The UI never
    // interprets arbitrary ffmpeg diagnostics as progress.
    internal sealed class RenderProgress
    {
        private const string Prefix = "ZNAKE_RENDER_PROGRESS";
        internal readonly string Phase, Codec;
        internal readonly long Done, Total, Milliseconds;
        internal RenderProgress(string phase, long done, long total, string codec, long milliseconds)
        { Phase=phase; Done=done; Total=total; Codec=codec; Milliseconds=milliseconds; }

        internal string Line()
        {
            return String.Join("|",new[]{Prefix,Phase,Done.ToString(CultureInfo.InvariantCulture),
                Total.ToString(CultureInfo.InvariantCulture),Codec??"",Milliseconds.ToString(CultureInfo.InvariantCulture)});
        }
        internal static void Emit(string phase, long done, long total, string codec, long milliseconds)
        {
            Console.WriteLine(new RenderProgress(phase,done,total,codec,milliseconds).Line());
            Console.Out.Flush();
        }
        internal static bool TryParse(string line, out RenderProgress progress)
        {
            progress=null;
            if (String.IsNullOrEmpty(line) || line.Length>256) return false;
            string[] p=line.Split('|');
            long done,total,ms;
            if(p.Length!=6 || p[0]!=Prefix ||
                (p[1]!="validate" && p[1]!="select" && p[1]!="frames" && p[1]!="finalize" && p[1]!="retry" && p[1]!="complete") ||
                !Int64.TryParse(p[2],NumberStyles.None,CultureInfo.InvariantCulture,out done) ||
                !Int64.TryParse(p[3],NumberStyles.None,CultureInfo.InvariantCulture,out total) ||
                !Int64.TryParse(p[5],NumberStyles.None,CultureInfo.InvariantCulture,out ms) ||
                (total>0 && done>total) || (p[1]=="complete" && (total==0 || done!=total))) return false;
            progress=new RenderProgress(p[1],done,total,p[4],ms);return true;
        }
        internal double Percent
        {
            get { return Phase=="complete" ? 100 : Total==0 ? 0 : Math.Min(99.9,100.0*Done/Total); }
        }
        internal double FramesPerSecond { get { return Milliseconds>0 ? Done/(Milliseconds/1000.0) : 0; } }
        internal double? RemainingSeconds
        {
            get { return Phase=="frames" && Done>0 && Total>=Done && Milliseconds>=1000 ?
                (double?)(Total-Done)/FramesPerSecond : null; }
        }
    }

    // Shared export policy. The replay executable enforces the hard limit; the
    // panel uses the warning threshold to ask before launching a large export.
    internal static class RenderLimits
    {
        internal const long WarnExportFrameLimit = 100000;
        internal const long LargeExportFrameLimit = 1000000;
    }
}
