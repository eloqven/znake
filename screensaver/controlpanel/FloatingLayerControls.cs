using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace Znake.ControlPanel
{
    internal sealed class FloatingLayerControls : Control
    {
        private readonly CheckBox[] checks;
        private readonly TrackBar[] tracks;
        private int active=-1,selected=0;
        private int unit=1;
        private int RowHeight {get{return 26*unit;}}
        private int LeftTrack {get{return 90*unit;}}
        private int TrackLength {get{return 76*unit;}}
        internal FloatingLayerControls(CheckBox[] checks, TrackBar[] tracks)
        {
            this.checks=checks;this.tracks=tracks;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable,true);
            TabStop=true;AccessibleName="Preview layers and opacity";
            for(int i=0;i<4;i++){
                checks[i].CheckedChanged+=delegate{Invalidate();};
                tracks[i].ValueChanged+=delegate{Shape();};
            }
            Shape();
        }
        protected override void OnFontChanged(EventArgs e){base.OnFontChanged(e);if(checks!=null)Shape();}
        private Rectangle Box(int i){return new Rectangle(2*unit,i*RowHeight+5*unit,13*unit,13*unit);}
        private int Thumb(int i){return LeftTrack+(int)Math.Round(TrackLength*tracks[i].Value/100.0);}
        private GraphicsPath LabelPath(int i){
            var p=new GraphicsPath();
            p.AddString(checks[i].Text,Font.FontFamily,(int)FontStyle.Bold,13*unit,new PointF(19*unit,i*RowHeight+3*unit),StringFormat.GenericDefault);
            return p;
        }
        private void Shape(){
            if(IsDisposed||checks==null)return;
            unit=Math.Max(1,(int)Math.Round(Font.Size/9f));
            Size=new Size(174*unit,4*RowHeight);
            var shape=new Region();shape.MakeEmpty();
            for(int i=0;i<4;i++){
                shape.Union(Box(i));
                using(var p=LabelPath(i)){
                    using(var outline=(GraphicsPath)p.Clone())
                    using(var pen=new Pen(Color.Black,2*unit)){outline.Widen(pen);shape.Union(outline);}
                    shape.Union(p);
                }
                int y=i*RowHeight+12*unit;
                shape.Union(new Rectangle(LeftTrack-2*unit,y-2*unit,TrackLength+4*unit,5*unit));
                shape.Union(new Rectangle(Thumb(i)-5*unit,y-6*unit,11*unit,13*unit));
            }
            Region previous=Region;Region=shape;if(previous!=null)previous.Dispose();
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            e.Graphics.Clear(Color.FromArgb(24,28,32));
            for(int i=0;i<4;i++){
                Rectangle b=Box(i);
                using(var pen=new Pen(Color.White,unit))e.Graphics.DrawRectangle(pen,b.X,b.Y,b.Width-1,b.Height-1);
                if(checks[i].Checked)
                    using(var pen=new Pen(Color.LightGreen,2*unit))e.Graphics.DrawLines(pen,new[]{new Point(b.X+2*unit,b.Y+6*unit),new Point(b.X+5*unit,b.Y+10*unit),new Point(b.X+11*unit,b.Y+2*unit)});
                using(var p=LabelPath(i))
                using(var pen=new Pen(Color.Black,2*unit)){e.Graphics.DrawPath(pen,p);e.Graphics.FillPath(Brushes.White,p);}
                int y=i*RowHeight+12*unit;
                using(var pen=new Pen(Color.Silver,2*unit))e.Graphics.DrawLine(pen,LeftTrack,y,LeftTrack+TrackLength,y);
                using(var pen=new Pen(Color.LightGreen,2*unit))e.Graphics.DrawLine(pen,LeftTrack,y,Thumb(i),y);
                e.Graphics.FillRectangle(i==selected&&Focused?Brushes.LightGreen:Brushes.White,Thumb(i)-4*unit,y-5*unit,9*unit,11*unit);
            }
        }
        private void Change(int x){if(active>=0)tracks[active].Value=Math.Max(0,Math.Min(100,(int)Math.Round((x-LeftTrack)*100.0/TrackLength)));}
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
            int i=e.Y/RowHeight;if(i<0||i>=4)return;
            Focus();selected=i;
            if(e.X<LeftTrack-6*unit)checks[i].Checked=!checks[i].Checked;
            else{active=i;Capture=true;Change(e.X);}
            Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(Capture)Change(e.X);}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(e.Button==MouseButtons.Left){active=-1;Capture=false;}}
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)active=-1;}
        protected override bool IsInputKey(Keys k){return k==Keys.Up||k==Keys.Down||k==Keys.Left||k==Keys.Right||base.IsInputKey(k);}
        protected override void OnKeyDown(KeyEventArgs e){
            base.OnKeyDown(e);
            switch(e.KeyCode){
                case Keys.Up:selected=(selected+3)%4;break;
                case Keys.Down:selected=(selected+1)%4;break;
                case Keys.Left:tracks[selected].Value=Math.Max(0,tracks[selected].Value-1);break;
                case Keys.Right:tracks[selected].Value=Math.Min(100,tracks[selected].Value+1);break;
                case Keys.Space:checks[selected].Checked=!checks[selected].Checked;break;
                default:return;
            }
            e.Handled=true;Invalidate();
        }
    }
}
