using System;
using System.Windows;
using System.Windows.Input;

namespace SentoBar;

public sealed partial class SettingsWindow
{
    private void FlushPreferenceChanges()
    {
        Keyboard.ClearFocus();saveTimer.Stop();app.FlushPreferenceEditors();app.ChangeSettings();
    }
    private void ResetPreferences(string? category)
    {
        if(MessageBox.Show(this,PreferenceReset.Summary(category),Localization.Text("Reset preferences"),MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
        try{FlushPreferenceChanges();PreferenceReset.Reset(app.Store,app.Settings,category);app.ChangeSettings();Navigate(current);SetSaveFeedback("Preferences reset. The backup can be restored in Application.",success:true);}
        catch(Exception ex){SetSaveFeedback(Localization.Format("Reset aborted: {0}",ex.Message),error:true);app.Store.Log(ex);}
    }
    private void RestorePreferences()
    {
        if(MessageBox.Show(this,Localization.Text("Restore the last preference backup? Startup, clipboard capture/history and saved content are kept."),Localization.Text("Restore preferences"),MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
        try{FlushPreferenceChanges();PreferenceReset.Restore(app.Store,app.Settings);app.ChangeSettings();Navigate(current);SetSaveFeedback("Preference backup restored.",success:true);}
        catch(Exception ex){SetSaveFeedback(Localization.Format("Restore aborted: {0}",ex.Message),error:true);app.Store.Log(ex);}
    }
}
