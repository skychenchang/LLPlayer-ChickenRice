using System.Windows;
using System.Windows.Controls;
using LLPlayer.ViewModels;

namespace LLPlayer.Views;

public partial class ChickenRiceEngineDialog : UserControl
{
    public ChickenRiceEngineDialog()
    {
        InitializeComponent();

        DataContext = ((App)Application.Current).Container.Resolve<ChickenRiceEngineDialogVM>();
    }
}
