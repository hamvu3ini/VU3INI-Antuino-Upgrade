using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Vu3ini.Antuino.Core;

namespace Vu3ini.Antuino.UI
{
    /// <summary>What the pages share: the port, the programmer and the USB link.</summary>
    public sealed class Session
    {
        public readonly Programmer Programmer = new Programmer();
        public readonly DeviceLink Link = new DeviceLink();
        public string Port = "";
        public int BootSpeed;
        public Backup LastBackup;
        /// <summary>True while memory is being written. The window refuses to close then.</summary>
        public bool Writing;
        public event Action LinkChanged;
        public void RaiseLinkChanged() { Action h = LinkChanged; if (h != null) h(); }
    }

    /// <summary>Base for all pages: title, safe running of long work, messages.</summary>
    public class Page : UserControl
    {
        protected readonly Session Session;
        private readonly Label message;
        protected readonly Panel Body;
        public bool Busy { get; private set; }

        protected Page(Session session, string title, string subtitle)
        {
            Session = session;
            BackColor = Theme.Back;
            Font = Theme.Normal;
            Padding = new Padding(Theme.Px(20), Theme.Px(12), Theme.Px(20), Theme.Px(6));
            Body = new Panel();
            message = Theme.Label("", Theme.Strong);
            message.AutoSize = false;
            message.Height = Theme.Px(40);
            Label head = Theme.Label(title, Theme.Title, Theme.Navy), sub = Theme.Label(subtitle, null, Theme.Dim);
            message.Dock = DockStyle.Bottom;
            Theme.Stack(this, head, sub, Body);
            Controls.Add(message);
        }

        protected void Say(string text, bool bad = false) { message.ForeColor = bad ? Theme.Bad : Theme.Good; message.Text = text; }

        /// <summary>Runs work without freezing the window. Turns the errors we expect into a plain message.</summary>
        protected async Task<bool> Guard(Func<Task> work)
        {
            if (Busy) return false;
            Busy = true;
            BusyChanged();
            Say("");
            try { await work(); return true; }
            catch (OperationCanceledException) { Say("Stopped."); }
            catch (Exception e)
            {
                if (!(e is DeviceException || e is ProgrammerException || e is InvalidDataException || e is InvalidOperationException
                    || e is IOException || e is UnauthorizedAccessException)) throw;
                Log.Write(GetType().Name + ": " + e);
                Say(e.Message, true);
            }
            finally
            {
                Busy = false;
                if (!IsDisposed) BusyChanged();
            }
            return false;
        }

        protected virtual void BusyChanged() { }
        public virtual void Shown() { }
        public virtual void Hidden() { }

        protected async Task Connect()
        {
            if (Session.Link.IsOpen) return;
            if (string.IsNullOrEmpty(Session.Port))
            {
                var likely = PortFinder.List().FindAll(p => p.LooksLikeAntuino);
                if (likely.Count != 1) throw new DeviceException("Choose the Antuino's port on the Upgrade page, step 1.");
                Session.Port = likely[0].Port;
            }
            Say("Connecting to " + Session.Port + "...");
            await Session.Link.OpenAsync(Session.Port, System.Threading.CancellationToken.None);
            Say("");
            Session.RaiseLinkChanged();
        }
    }
}
