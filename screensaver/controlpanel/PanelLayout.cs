using System;
using System.Drawing;
using System.Windows.Forms;
namespace Znake.ControlPanel
{
    internal static class PanelLayout
    {
        internal static string FlagGroup(string flag)
        {
            switch(flag) {
            case "--seconds": case "--until-extinction": case "--pace": case "--per-tick": case "--fps": case "--ticks-per-frame": return "timing";
            case "--cast": case "--seed": case "--spawn": return "population";
            case "--browser-berry-ai": case "--no-wrap": case "--prefer-berry-colors": case "--lifelong-bond": case "--falling-damage": case "--flash-fall-landing": return "gameplay";
            case "--vine-shrink-rate": return "ecology";
            case "--folder": case "--stop-file": case "--background": case "--saved-snake": case "--continue-from": return "paths";
            default: return "system";
            }
        }
        internal static Color ParameterColor(ThemePalette p,string group)
        {
            bool dark=p.Mode==ThemeMode.Dark;
            switch(group) {
            case "timing": return dark?Color.FromArgb(104,222,231):Color.FromArgb(0,100,115);
            case "population": return dark?Color.FromArgb(141,226,152):Color.FromArgb(30,112,51);
            case "gameplay": return dark?Color.FromArgb(205,170,255):Color.FromArgb(107,53,153);
            case "ecology": return dark?Color.FromArgb(255,201,111):Color.FromArgb(133,82,0);
            case "paths": return dark?Color.FromArgb(143,193,255):Color.FromArgb(25,81,158);
            default:return p.Ink;
            }
        }
        internal static void FitText(TextBoxBase box)
        {
            if(box.Width<40)return;
            int height=TextRenderer.MeasureText(box.Text+" ",box.Font,new Size(Math.Max(15,box.ClientSize.Width-12),int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl|TextFormatFlags.NoPrefix).Height+12;
            height=Math.Max(box.Font.Height+10,height);
            if(box.Height!=height)box.Height=height;
        }
        internal static void Wrap(TextBoxBase box)
        {
            box.Multiline=true; box.WordWrap=true;
            box.Anchor=AnchorStyles.Left|AnchorStyles.Right;
            var text=box as TextBox; if(text!=null) text.ScrollBars=ScrollBars.None;
            box.TextChanged+=delegate{FitText(box);};
            box.SizeChanged+=delegate{FitText(box);};
            box.FontChanged+=delegate{FitText(box);};
        }
        internal static Control PathRow(TextBox box, Button browse)
        {
            Wrap(box);
            var row=new TableLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Fill,ColumnCount=2,Margin=Padding.Empty};
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.Controls.Add(box,0,0); row.Controls.Add(browse,1,0);
            browse.Anchor=AnchorStyles.Top|AnchorStyles.Right;
            return row;
        }
        internal static Label ParameterLabel(string name,string group)
        {return new Label{Text=name,AutoSize=true,Anchor=AnchorStyles.Left,Tag="param:"+group};}
        internal static void Pair(TableLayoutPanel t,int row,int col,string title,string group,Control value,bool stretch)
        {
            while(t.RowStyles.Count<=row)t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(ParameterLabel(title,group),col,row);
            value.Anchor=stretch?AnchorStyles.Left|AnchorStyles.Right:AnchorStyles.Left;
            if(!stretch && (value is NumericUpDown || value is ComboBox))value.Width=110;
            t.Controls.Add(value,col+1,row);
        }
        internal static void Full(TableLayoutPanel t,int row,string title,string group,Control value)
        {
            Pair(t,row,0,title,group,value,true);
            t.SetColumnSpan(value,t.ColumnCount-1);
        }
    }
}