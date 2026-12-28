using System;

namespace Shizhen
{
    internal sealed class Hotkeys
    {
        readonly Func<int,uint,uint,bool> register;
        readonly Action<int> release;
        int[] ids=new int[Options.Commands.Length];
        Options active;

        public Hotkeys(Func<int,uint,uint,bool> register,Action<int> release)
        {
            this.register=register;
            this.release=release;
        }

        int Existing(Options next,int row)
        {
            int old=active==null?-1:active.Find(next.Prefix[row],next.Key[row]);
            return old<0?0:ids[old];
        }

        public bool Available(Options next,int row)
        {
            if(!next.Enabled(row) || Existing(next,row)!=0) return true;
            if(!register(190,next.Flags(row),next.Code(row))) return false;
            release(190);
            return true;
        }

        // Keep working shortcuts registered while changing or swapping them. On failure,
        // release only the new reservations. At startup a conflict must not disable the rest.
        public int Apply(Options next,Action save,bool startup=false)
        {
            if(!next.Valid()) throw new ArgumentException("快捷键无效或重复。");
            var pending=new int[ids.Length];
            int candidate=101;
            try
            {
                for(int i=0;i<ids.Length;i++)
                {
                    if(!next.Enabled(i)) continue;
                    pending[i]=Existing(next,i);
                    if(pending[i]!=0) continue;
                    while(Array.IndexOf(ids,candidate)>=0) candidate++;
                    if(register(candidate,next.Flags(i),next.Code(i))) pending[i]=candidate++;
                    // An existing conflict must not block changes to other shortcuts or privacy.
                    else if(!startup && (active==null || active.Find(next.Prefix[i],next.Key[i])!=i)) return i;
                }
                save();
                active=next;
                var old=ids;
                ids=pending;
                pending=old;
                return -1;
            }
            finally
            {
                foreach(int id in pending)
                    if(id!=0 && Array.IndexOf(ids,id)<0) release(id);
            }
        }

        public bool Bound(int row) { return ids[row]!=0; }
        public int Command(int id,long data)
        {
            int i=id==0?-1:Array.IndexOf(ids,id);
            // Ignore queued messages belonging to a previous assignment of this id.
            return i>=0 && (data&0xF)==(active.Flags(i)&0xF) && ((data>>16)&0xFFFF)==active.Code(i)?i:-1;
        }

        public void Close()
        {
            foreach(int id in ids) if(id!=0) release(id);
            Array.Clear(ids,0,ids.Length);
            active=null;
        }
    }
}
