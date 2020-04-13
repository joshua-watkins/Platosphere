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

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }
}