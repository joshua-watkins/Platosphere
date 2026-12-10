using System;
using System.ComponentModel;

namespace Platosphere.ViewModel
{
    public abstract class Tab : INotifyPropertyChanged
    {
        private string title = "Title not set!";
        public string Title
        {
            get => title;
            protected set
            {
                title = value;
                OnPropertyChanged(nameof(Title));
            }
        }

        private bool isActive;
        /// <summary>True while this is the selected tab. Views use it to stop work (such as rendering) when hidden.</summary>
        public bool IsActive
        {
            get => isActive;
            set
            {
                if (value != isActive)
                {
                    isActive = value;
                    OnPropertyChanged(nameof(IsActive));
                }
            }
        }

        /// <summary>
        /// True when the tab has changes that saving would keep. Closing it then asks whether to save first.
        /// </summary>
        public virtual bool IsDirty => false;

        /// <summary>True once the tab has been closed. It's never shown again.</summary>
        public bool IsClosed { get; private set; }

        /// <summary>
        /// Raised once, when the tab is closed, after it has stopped being the active tab. Views release what they
        /// hold for it here, such as a world tab's graphics device.
        /// </summary>
        public event EventHandler Closed;

        /// <summary>Marks the tab closed and raises <see cref="Closed"/>. Called by <see cref="Main"/>.</summary>
        internal void Close()
        {
            if (IsClosed)
                return;
            IsClosed = true;
            OnClosed();
            Closed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Lets a tab release what it holds when it's closed.</summary>
        protected virtual void OnClosed()
        {
        }

        // The tab view uses this as each tab's accessible name; without it, screen readers announce the class name.
        public override string ToString() => Title;

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}
