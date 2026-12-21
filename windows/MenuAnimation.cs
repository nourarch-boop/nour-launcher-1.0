using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace NourLauncher {
    // Convert physical screen pixels to the relative point WPF scales about.
    internal struct LauncherAnchor {
        internal readonly System.Drawing.Rectangle Screen;
        internal readonly Point Origin;
        internal LauncherAnchor(System.Drawing.Rectangle screen,Point point){
            Screen=screen;
            Origin=new Point(Math.Max(0,Math.Min(1,(point.X-screen.Left)/screen.Width)),
                             Math.Max(0,Math.Min(1,(point.Y-screen.Top)/screen.Height)));
        }
    }

    internal sealed partial class Menu {
        internal Func<System.Drawing.Rectangle,LauncherAnchor?> ResolveLauncherAnchor;
        private System.Drawing.Rectangle animationScreen;
        // Keep the transparent host fixed to the monitor. Scale the complete launcher
        // around the launcher icon, independently of the Frame's small-screen layout transform.
        private readonly ScaleTransform zoom=new ScaleTransform(0,0);
        private readonly Grid surface,glassLayer;
        private readonly UIElement[] fadeTargets;
        private ClockGroup transition;

        // The window remains visible until the last closing frame. Toggle follows intent.
        internal bool IsOpen {get;private set;}

        // WPF KeySpline approximates the two directions differently, which can move
        // the far edge several pixels on reversal. Sample the same curve both ways.
        private sealed class LauncherEase : IEasingFunction {
            private readonly bool open;
            internal LauncherEase(bool open){this.open=open;}
            public double Ease(double time){
                if(time<=0 || time>=1)return time;
                double x=open?time:1-time,lo=0,hi=1;
                // Invert the monotonic x coordinate of cubic-bezier(.22,1,.36,1).
                // 24 bisections bound the parameter error below 1 / 16 million.
                for(int i=0;i<24;i++){
                    double t=(lo+hi)*.5,u=1-t;
                    double position=3*u*u*t*.22+3*u*t*t*.36+t*t*t;
                    if(position<x)lo=t;else hi=t;
                }
                double remaining=1-(lo+hi)*.5;
                double y=1-remaining*remaining*remaining;
                return open?y:1-y;
            }
        }

        private void Animate(bool open) {
            // A completed opening can span dock changes. The full-size transform is
            // independent of its origin, so it is safe to retarget here, never in flight.
            if(!open && transition==null && ResolveLauncherAnchor!=null){
                var target=ResolveLauncherAnchor(animationScreen);
                if(target.HasValue && target.Value.Screen==animationScreen)surface.RenderTransformOrigin=target.Value.Origin;
                else if(!target.HasValue)surface.RenderTransformOrigin=TaskbarStartButton.Origin(animationScreen);
            }
            IsOpen=open;
            surface.IsHitTestVisible=open;
            bool freshOpen=open && transition==null;
            double start=0;
            if(transition!=null){
                // Mirror elapsed time on the reversed spline, including the fade. No
                // second desktop capture, position jump or outstanding hide callback.
                start=1-(transition.CurrentProgress??0);
                transition.Completed-=AnimationCompleted;
                if(start>=1){FinishAnimation();return;}
                transition.Controller.Remove();
            }else if(RenderCapability.Tier>0){
                // Cache the blur and only the visible parts of scrollable lists.
                glassLayer.CacheMode=new BitmapCache();
                foreach(var target in fadeTargets)target.CacheMode=new BitmapCache();
            }

            var duration=TimeSpan.FromMilliseconds(open?350:250);
            var motion=new DoubleAnimation(open?0:1,open?1:0,duration){EasingFunction=new LauncherEase(open)};
            var fade=new DoubleAnimation(open ? .45 : 1,open ? 1 : .45,duration){
                EasingFunction=new QuadraticEase{EasingMode=open?EasingMode.EaseOut:EasingMode.EaseIn}
            };

            // One WPF clock, with no fixed per-frame timer or layout changes.
            var timeline=new ParallelTimeline{Duration=duration};
            timeline.Children.Add(motion);
            timeline.Children.Add(fade);
            if(freshOpen)timeline.BeginTime=null;
            transition=timeline.CreateClock();
            transition.Completed+=AnimationCompleted;
            if(freshOpen){
                // Let the first layout/render pass finish before starting the 350 ms.
                var clock=transition;
                Window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
                    if(transition==clock)clock.Controller.Begin();
                }));
            }else if(start>0){
                transition.Controller.SeekAlignedToLastTick(TimeSpan.FromTicks((long)(start*duration.Ticks)),TimeSeekOrigin.BeginTime);
            }
            var scaleClock=(AnimationClock)transition.Children[0];
            zoom.ApplyAnimationClock(ScaleTransform.ScaleXProperty,scaleClock);
            zoom.ApplyAnimationClock(ScaleTransform.ScaleYProperty,scaleClock);
            foreach(var target in fadeTargets)target.ApplyAnimationClock(UIElement.OpacityProperty,(AnimationClock)transition.Children[1]);
        }

        private void AnimationCompleted(object sender,EventArgs args) {
            if(sender==transition)FinishAnimation();
        }

        private void FinishAnimation() {
            StopAnimation();
            if(!IsOpen)FinishHide();
            if(renderPending)RenderCatalog();
        }

        private void StopAnimation() {
            if(transition==null)return;
            transition.Completed-=AnimationCompleted;
            transition.Controller.Remove();
            transition=null;
            zoom.ScaleX=zoom.ScaleY=IsOpen?1:0;
            zoom.ApplyAnimationClock(ScaleTransform.ScaleXProperty,null);
            zoom.ApplyAnimationClock(ScaleTransform.ScaleYProperty,null);
            glassLayer.CacheMode=null;
            foreach(var target in fadeTargets){
                target.ApplyAnimationClock(UIElement.OpacityProperty,null);
                target.CacheMode=null;
            }
        }
    }
}
