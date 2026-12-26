using System;
using System.Linq;
namespace MiTap {
    enum Motion { Tap, Down, Up }
    internal sealed class Gesture {
        class State {
            public int Sources;
            public long Start, Last, Next, Deferred;
            public bool Handled, Native, Second;
            public string Held;
            public IntPtr Owner;
        }
        readonly Layout layout;
        readonly Action<int,string,Motion,IntPtr> emit;
        readonly State[] keys=Enumerable.Range(0,13).Select(n=>new State()).ToArray();
        public Gesture(Layout settings,Action<int,string,Motion,IntPtr> deliver){layout=settings;emit=deliver;}
        void Drop(int index) {
            State k=keys[index];
            if(k.Held!=null) emit(index,k.Held,Motion.Up,k.Owner);
            keys[index]=new State();
        }
        public void Reset(){for(int i=0;i<keys.Length;i++)Drop(i);}
        public void ClearKey(int index){Drop(index);}
        void Fire(int i,int slot,Motion how) {
            var k=keys[i];var b=layout.Items[i];string action=b.Actions[slot];
            if(action=="" || !b.Enabled)return;
            if(k.Native && action==Layout.Native[i] && (slot==0 || how==Motion.Down || (slot==2 && b.Actions[0]==action)))return;
            if(how==Motion.Down)k.Held=action;
            emit(i,action,how,k.Owner);
        }
        public void Edge(int i,bool down,int source,long now,IntPtr window) {
            if(i<0 || i>=13 || i==6 || !layout.Items[i].Enabled || window==IntPtr.Zero)return;
            var k=keys[i];var b=layout.Items[i];
            if(k.Owner!=window || (k.Sources!=0 && now-k.Last>15000)) {Drop(i);k=keys[i];}
            if(k.Deferred>0 && now>=k.Deferred) {Fire(i,0,Motion.Tap);k.Deferred=0;}
            if(down) {
                k.Last=now;
                if(k.Sources!=0){k.Sources|=source; k.Native|=(source==1);return;}
                k.Second=k.Deferred>0;k.Deferred=0;
                k.Owner=window;k.Start=now;k.Sources=source;k.Native=source==1;
                k.Handled=false;k.Next=0;
                if(b.Hold==3){Fire(i,0,Motion.Down);k.Handled=true;}
            } else {
                if((k.Sources & source)==0)return;
                TickOne(i,now);
                if(k!=keys[i])return;
                k.Sources&=~source;
                if(k.Sources!=0)return;
                if(k.Held!=null){Drop(i);return;}
                if(!k.Handled) {
                    if(k.Second) Fire(i,1,Motion.Tap);
                    else if(b.Actions[1]!="")k.Deferred=now+layout.DoubleMs;
                    else Fire(i,0,Motion.Tap);
                }
                k.Second=false;
            }
        }
        void TickOne(int i,long now) {
            var k=keys[i];var b=layout.Items[i];
            if(k.Deferred>0 && now>=k.Deferred){k.Deferred=0;Fire(i,0,Motion.Tap);}
            if(k.Sources==0)return;
            if(now-k.Last>=15000 || now-k.Start>30000){Drop(i);return;}
            if(k.Next!=0 && now>=k.Next) {
                k.Next=now+layout.RepeatMs;
                Fire(i,b.Hold==1?0:2,Motion.Tap);
            }
            if(k.Handled || !b.HasLong)return;
            int delay=b.Hold==1?Math.Min(350,layout.LongMs):layout.LongMs;
            if(now-k.Start<delay)return;
            if(k.Second){Fire(i,0,Motion.Tap);k.Second=false;}
            k.Handled=true;
            if(b.Hold==1 || b.Hold==2)k.Next=now+layout.RepeatMs;
            Fire(i,b.Hold==1?0:2,b.Hold==4?Motion.Down:Motion.Tap);
        }
        public void Poll(long now,IntPtr foreground){
            for(int i=0;i<keys.Length;i++){
                var k=keys[i];if(k.Sources==0 && k.Deferred==0)continue;
                if(k.Owner!=foreground){Drop(i);continue;}
                TickOne(i,now);
            }
        }
    }
}
