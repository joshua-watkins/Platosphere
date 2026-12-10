using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Platosphere.View
{
    public class TabTemplateSelector : DataTemplateSelector
    {
        public DataTemplate NewTabTemplate { get; set; }
        public DataTemplate WorldTabTemplate { get; set; }

        protected override DataTemplate SelectTemplateCore(object item)
        {
            if (item is ViewModel.NewTab)
                return NewTabTemplate;
            if (item is ViewModel.WorldTab)
                return WorldTabTemplate;
            return base.SelectTemplateCore(item);
        }

        protected override DataTemplate SelectTemplateCore(object item, DependencyObject container)
        {
            return SelectTemplateCore(item);
        }
    }
}