// .NET Framework 4.8 WPF only. QA executables only, never shipped in Prism.
// The fault is confined to a detached sample, even in the private desktop test.
using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Prism
{
    public static class GlassBusyTest
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        const int SafetyMs = 850;
        static FieldInfo Member(Type type, string name)
        {
            return type.GetField(name, Private) ?? throw new MissingFieldException(type.FullName, name);
        }
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
        sealed class Sample
        {
            public readonly Glass View = new Glass("dock", 39);
            public readonly Action Draw;
            public WriteableBitmap Texture => (WriteableBitmap)Member(typeof(Glass), "field").GetValue(View);
            public Sample()
            {
                View.Measure(new Size(1212, 78));
                View.Arrange(new Rect(0, 0, 1212, 78));
                View.UpdateLayout();
                Draw = (Action)Delegate.CreateDelegate(typeof(Action), View, typeof(Glass).GetMethod("DrawRays", Private));
                Check(!View.IsVisible && Texture != null, "Expected a detached Dock with its own texture");
                Draw(); // JIT the draw path before timing
            }
            public int[] Read()
            {
                var bitmap = Texture;
                var data = new int[bitmap.PixelWidth * bitmap.PixelHeight];
                bitmap.CopyPixels(data, bitmap.PixelWidth * 4, 0);
                return data;
            }
        }
        // Emulate an outstanding compositor copy only on our own, detached bitmap.
        // Preserve the original managed handle and fence. No native handle is closed.
        static async Task WhileBusy(WriteableBitmap image, Action draw, Action afterTimeout = null,
                                    Func<Action, Task> exercise = null)
        {
            var buffer = Member(typeof(WriteableBitmap), "_pBackBuffer");
            var fence = Member(typeof(WriteableBitmap), "_copyCompletedEvent");
            var locks = Member(typeof(WriteableBitmap), "_lockCount");
            var cached = buffer.GetValue(image);
            var original = (ManualResetEvent)fence.GetValue(image);
            Check(cached != null && (uint)locks.GetValue(image) == 0, "Texture not idle");
            using (var busy = new ManualResetEvent(false))
            using (var done = new ManualResetEvent(false))
            {
                const int sustainedMs = 2100;
                int rescueMs = exercise != null ? 4000 : SafetyMs + (afterTimeout == null ? 0 : sustainedMs);
                var rescue = new Thread(() => { if (!done.WaitOne(rescueMs)) busy.Set(); });
                rescue.IsBackground = true;
                rescue.Start();
                try
                {
                    fence.SetValue(image, busy);
                    buffer.SetValue(image, null);
                    // Prove the injected condition actually blocks a zero-time WPF lock.
                    if (image.TryLock(new Duration(TimeSpan.Zero)))
                    {
                        image.Unlock();
                        throw new InvalidOperationException("Fault injection did not hold the back buffer");
                    }
                    void VerifyDraw(Action step)
                    {
                        var clock = Stopwatch.StartNew();
                        step();
                        clock.Stop();
                        bool released = busy.WaitOne(0);
                        double elapsed = clock.Elapsed.TotalMilliseconds;
                        Console.WriteLine("DrawRays {0:F3} ms; safety release {1} ms; released={2}", elapsed, rescueMs, released);
                        Check(!released && elapsed < 120, "Drawing waited for a busy compositor");
                        Check((uint)locks.GetValue(image) == 0, "Unbalanced bitmap lock");
                    }
                    VerifyDraw(draw);
                    if (exercise != null)
                    {
                        await exercise(draw);
                        Check(!busy.WaitOne(0), "Dispatcher did not finish before the safety release");
                        Check((uint)locks.GetValue(image) == 0, "Unbalanced lock after UI activity");
                    }
                    if (afterTimeout != null)
                    {
                        // Keep the old bitmap busy throughout the real two-second fallback.
                        Thread.Sleep(sustainedMs);
                        VerifyDraw(draw);
                        VerifyDraw(afterTimeout);
                    }
                }
                finally
                {
                    done.Set();
                    busy.Set();
                    rescue.Join();
                    buffer.SetValue(image, cached);
                    fence.SetValue(image, original);
                }
            }
        }
        internal static Task WithBusySurface(Func<Action, Task> exercise)
        {
            var sample = new Sample();
            return WhileBusy(sample.Texture, sample.Draw, exercise: exercise);
        }
        static void Run()
        {
            Theme.CanSave = false;
            Theme.Use(0);
            Check(Theme.Animate, "Motion disabled by the host");
            var actual = new Sample();
            var control = new Sample();
            var previous = actual.Read();
            actual.View.SetTime(1.5, .67);
            control.View.SetTime(1.5, .67);
            control.Draw();
            var expected = control.Read();
            Check(!previous.SequenceEqual(expected), "Control frame did not change");
            // A busy compositor can stay behind for multiple frames. Time and
            // hover still advance, but missed frames must not re-shade the buffer.
            void RepeatedMiss()
            {
                actual.Draw();
                var work=(int[])Member(typeof(Glass),"pixels").GetValue(actual.View);
                var before=(int[])work.Clone();
                for(int i=0;i<12;i++)
                {
                    double t=1.75+i*.43, hover=i%3==0 ? -1 : (i%5)*.25;
                    actual.View.SetTime(t,hover);
                    control.View.SetTime(t,hover);
                    actual.Draw();
                }
                Check(work.SequenceEqual(before),"Repainted on consecutive fence misses");
            }
            WhileBusy(actual.Texture, RepeatedMiss).GetAwaiter().GetResult();
            control.Draw();
            var newest = control.Read();
            Check(!expected.SequenceEqual(newest),"Hover control did not advance");
            Check(previous.SequenceEqual(actual.Read()), "Busy draw did not preserve last good frame");
            actual.Draw();
            Check(newest.SequenceEqual(actual.Read()), "Recovered frame differs from unblocked control");
            Console.WriteLine("PASS skipped 12 stalled redraws and recovered {0} exact pixels", newest.Length);
            // Check the published subrectangle against all CPU rows as the
            // halo moves up and back down, including previously bright rows.
            var pixels=(int[])Member(typeof(Glass),"pixels").GetValue(actual.View);
            for(int i=0;i<16;i++)
            {
                double t=7.2+i*.38, hover=i%2==0 ? .78 : -1;
                actual.View.SetTime(t,hover);
                control.View.SetTime(t,hover);
                actual.Draw();
                Check(pixels.SequenceEqual(actual.Read()),"Stale pixel outside dirty region");
            }
            Console.WriteLine("PASS exact full texture across 16 partial updates");
            var stale = actual.Texture;
            actual.View.SetTime(2.4, .31);
            control.View.SetTime(2.4, .31);
            control.Draw();
            WhileBusy(stale, actual.Draw, () =>
            {
                Check(actual.Texture == stale, "Changed the retained texture outside of OnRender");
                Check(!actual.View.IsArrangeValid, "Persistent stall did not invalidate the Glass visual");
                actual.View.Measure(new Size(1212, 78));
                actual.View.Arrange(new Rect(0, 0, 1212, 78));
                actual.View.UpdateLayout();
                Check(actual.Texture != stale, "Stale texture was not replaced");
            }).GetAwaiter().GetResult();
            Check(control.Read().SequenceEqual(actual.Read()), "Rebound texture differs from unblocked control");
            Console.WriteLine("PASS replaced a still-busy texture after 2.1 s and matched the control");
        }
        [STAThread]
        public static int Main()
        {
            try { Run(); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
