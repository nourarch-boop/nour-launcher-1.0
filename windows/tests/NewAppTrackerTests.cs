using System;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace NourLauncher {
    internal static class NewAppTrackerTests {
        private static int count;
        private static void Check(bool value,string name){
            if(!value)throw new Exception("FAIL: "+name);
            Console.WriteLine("PASS: "+name);count++;
        }
        public static int Main(){
            var state=new NewAppTracker();
            Check(!state.Observe(new string[0],new string[0]) && !state.Initialized,"empty scan is not a baseline");
            Check(state.Observe(new[]{"old-a","old-b","recent"},new[]{"recent","not-present"}),"initial baseline stored");
            Check(state.IsUnread("RECENT") && !state.IsUnread("old-a") && !state.IsUnread("not-present"),"only recent existing shortcuts flagged");
            Check(state.Observe(new[]{"old-a","old-b","recent","new-app","new-other"},new string[0]),"new names detected");
            Check(state.IsUnread("new-app") && state.IsUnread("new-other"),"both categories have unread apps");
            Check(state.Acknowledge(new[]{"new-app","old-a"}) && !state.IsUnread("new-app") && state.IsUnread("new-other"),"acknowledge only selected category");
            Check(!state.Observe(new[]{"OLD-A","old-b","recent","new-app","new-other"},new string[0]),"same or casing-only names not reflagged");
            var serializer=new XmlSerializer(typeof(NewAppTracker));
            using(var memory=new MemoryStream()){
                serializer.Serialize(memory,state);memory.Position=0;
                state=(NewAppTracker)serializer.Deserialize(memory);
            }
            Check(state.Initialized && state.IsUnread("new-other") && !state.IsUnread("new-app"),"unread state persists via XML");
            state.Observe(new[]{"old-a"},new string[0]);
            Check(!state.Observe(new[]{"old-a","new-app"},new string[0]) && !state.IsUnread("new-app"),"temporary catalog omission does not reflag old apps");
            Check(state.Acknowledge(new[]{"recent","new-other"}) && state.Unread.Count==0,"all category acknowledgements clear alerts");
            Console.WriteLine(count+" checks passed");return 0;
        }
    }
}
