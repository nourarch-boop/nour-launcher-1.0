using System;
using System.Collections.Generic;
using System.Linq;

namespace NourLauncher {
    // Serializable per-user state. Only a successful catalog refresh changes the baseline.
    public sealed class NewAppTracker {
        public bool Initialized;
        public List<string> Known=new List<string>();
        public List<string> Unread=new List<string>();

        internal bool Observe(IEnumerable<string> apps,IEnumerable<string> recentShortcuts) {
            var current=new HashSet<string>(apps.Where(x=>!String.IsNullOrWhiteSpace(x)),StringComparer.OrdinalIgnoreCase);
            if(current.Count==0)return false;
            var known=new HashSet<string>(Known??new List<string>(),StringComparer.OrdinalIgnoreCase);
            var unread=new HashSet<string>(Unread??new List<string>(),StringComparer.OrdinalIgnoreCase);
            bool changed=!Initialized;
            if(!Initialized) {
                // On upgrade, recognize shortcuts genuinely created in the previous day,
                // but do not mark the entire existing catalog as new.
                foreach(string id in recentShortcuts)if(current.Contains(id))unread.Add(id);
                Initialized=true;
            } else {
                foreach(string id in current)if(!known.Contains(id))changed|=unread.Add(id);
            }
            foreach(string id in current)changed|=known.Add(id);
            if(changed) {
                Known=known.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToList();
                Unread=unread.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToList();
            }
            return changed;
        }
        internal bool IsUnread(string id) {
            return (Unread??new List<string>()).Contains(id,StringComparer.OrdinalIgnoreCase);
        }
        internal bool Acknowledge(IEnumerable<string> ids) {
            var set=new HashSet<string>(ids,StringComparer.OrdinalIgnoreCase);
            return Unread!=null && Unread.RemoveAll(set.Contains)>0;
        }
    }
}
