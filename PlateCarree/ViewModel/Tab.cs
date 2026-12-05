using System.ComponentModel;

namespace PlateCarree.ViewModel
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

        // The Pivot uses this as each tab's accessible name; without it, screen readers announce the class name.
        public override string ToString() => Title;

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}
