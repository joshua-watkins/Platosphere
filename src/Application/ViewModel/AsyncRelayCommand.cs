using System;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Platosphere.ViewModel
{
    /// <summary>
    /// A command whose work is asynchronous. Unlike an <c>async</c> lambda passed to <see cref="RelayCommand"/>
    /// (which compiles to <c>async void</c>, so any exception crashes the app), failures are caught and shown
    /// to the user. The command is disabled while it runs, so it can't be started twice at once.
    /// </summary>
    public class AsyncRelayCommand<T> : ICommand
    {
        private readonly Func<T, Task> execute;
        private readonly Func<T, bool> canExecute;
        private readonly string errorTitle;

        /// <param name="errorTitle">Dialog title if the work fails, such as "Couldn't save the world".</param>
        public AsyncRelayCommand(Func<T, Task> execute, Func<T, bool> canExecute, string errorTitle)
        {
            this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
            this.canExecute = canExecute;
            this.errorTitle = errorTitle;
        }

        private bool isRunning;
        public bool IsRunning
        {
            get => isRunning;
            private set
            {
                isRunning = value;
                OnCanExecuteChanged();
            }
        }

        public event EventHandler CanExecuteChanged;

        public void OnCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

        public bool CanExecute(object parameter) => !IsRunning && (canExecute == null || canExecute((T)parameter));

        /// <summary>Runs the work and waits for it. Exceptions are shown to the user, not rethrown.</summary>
        public async Task ExecuteAsync(T parameter)
        {
            if (IsRunning)
                return;

            IsRunning = true;
            try
            {
                await execute(parameter);
            }
            catch (Exception e)
            {
                await App.ShowErrorAsync(errorTitle, e);
            }
            finally
            {
                IsRunning = false;
            }
        }

        // ICommand.Execute must return void. This is the one place an async void is safe:
        // ExecuteAsync catches everything, so nothing can escape onto the dispatcher.
        async void ICommand.Execute(object parameter) => await ExecuteAsync((T)parameter);
    }

    /// <summary>An <see cref="AsyncRelayCommand{T}"/> that takes no parameter.</summary>
    public class AsyncRelayCommand : AsyncRelayCommand<object>
    {
        public AsyncRelayCommand(Func<Task> execute, string errorTitle) : this(execute, null, errorTitle)
        {
        }

        public AsyncRelayCommand(Func<Task> execute, Func<bool> canExecute, string errorTitle)
            : base(_ => execute(), canExecute == null ? null : _ => canExecute(), errorTitle)
        {
        }

        public Task ExecuteAsync() => ExecuteAsync(null);
    }
}
