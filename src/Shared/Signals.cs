using System;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace WhoDidThat
{
    /// <summary>The window runs as the user and the recorder may run as admin, so the user is given access by name.</summary>
    public static class Signals
    {
        static SecurityIdentifier Me { get { using (var i = WindowsIdentity.GetCurrent()) return i.User; } }
        public static EventWaitHandle Event(string name)
        {
            var s = new EventWaitHandleSecurity(); s.AddAccessRule(new EventWaitHandleAccessRule(Me, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            bool made; return EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, name, out made, s);
        }
        public static Mutex Single(string name, out bool first)
        {
            var s = new MutexSecurity(); s.AddAccessRule(new MutexAccessRule(Me, MutexRights.FullControl, AccessControlType.Allow));
            return MutexAcl.Create(true, name, out first, s);
        }
    }
}
