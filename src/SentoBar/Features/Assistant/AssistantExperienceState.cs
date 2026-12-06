using System;
namespace SentoBar;
internal sealed partial class AssistantRuntime
{
    internal const string VoiceInputOff="Voice input is off.";

    internal void SetVoiceInputEnabled(bool enabled)
    {
        if(Options.VoiceInputEnabled==enabled)return;
        Options.VoiceInputEnabled=enabled;
        try{app.Store.Save("assistant",Options);}
        catch{Options.VoiceInputEnabled=!enabled;throw;}

        PauseWake();
        wakeFailed=false;
        wakeWanted=enabled && Options.Enabled && Options.WakeWord.Enabled;
        wakeNotBefore=Environment.TickCount64+1200;
        WakeStatus=Localization.Text(!enabled?VoiceInputOff:
            wakeWanted?"Preparing wake listening…":"Wake word is off. Microphone stays off until you start voice.");
        if(!enabled)
        {
            CancelDictation();
            cancelSpeechCheck?.Invoke();
            if(StopActiveVoice())Status=Localization.Text(VoiceInputOff);
        }
        SetupChanged();
    }

    private bool StopActiveVoice()
    {
        var session=voice;
        voice=null;
        if(session!=null)voiceClosing=CloseVoice(session);
        voiceActivity.Reset();
        VoiceCaption="";
        Level=0;
        if(session==null)return false;
        state=AssistantState.Idle;
        return true;
    }

    internal void StopVoiceForConfiguration()
    {
        PauseWake();
        WakeStatus=Localization.Text(!Options.VoiceInputEnabled?VoiceInputOff:Options.WakeWord.Enabled?
            "Wake word paused · microphone off. Resume it in Options or from the tray.":
            "Wake word is off. Microphone stays off until you start voice.");
        CancelDictation();
        cancelSpeechCheck?.Invoke();
        if(StopActiveVoice())Status=Localization.Text("Voice stopped.");
        SetupChanged();
    }

    internal bool SpeechCheckBusy {get;private set;}
    private Action? cancelSpeechCheck;
    private bool resumeWakeAfterCheck;
    private int speechCheckWakeVersion;
    internal void BeginSpeechCheck(Action cancel,bool usesMicrophone=true){if(usesMicrophone && !Options.VoiceInputEnabled)throw new InvalidOperationException(Localization.Text(VoiceInputOff));if(SpeechCheckBusy || Speech.Busy || VoiceConnected || Busy)throw new InvalidOperationException(Localization.Text("Finish the current voice operation first."));bool resume=WakeArmed;StopSession();resumeWakeAfterCheck=resume;speechCheckWakeVersion=wakeVersion;SpeechCheckBusy=true;Speech.Testing=true;cancelSpeechCheck=cancel;}
    internal void EndSpeechCheck(){SpeechCheckBusy=false;Speech.Testing=false;cancelSpeechCheck=null;if(resumeWakeAfterCheck && speechCheckWakeVersion==wakeVersion && Options.VoiceInputEnabled && Options.Enabled && Options.WakeWord.Enabled){wakeWanted=true;wakeNotBefore=Environment.TickCount64+1200;WakeStatus=Localization.Text("Speech check ended · wake word will resume.");}resumeWakeAfterCheck=false;Notify();}
    internal string CaptureSummary=>(!Options.VoiceInputEnabled?Localization.Text(VoiceInputOff):WakeListening?Localization.Text("Wake listening"):WakeArmed?Localization.Text("Wake preparing"):Options.WakeWord.Enabled?Localization.Text("Wake paused"):Localization.Text("Wake off"))+" · "+(SpeechCheckBusy?Localization.Text("Speech test active"):DictationPhase==AssistantDictationPhase.Recording || VoiceConnected?Localization.Text("Mic on"):Localization.Text("Mic off"))+" · "+(Desktop.Sharing?Localization.Text("Sharing ")+Desktop.SourceName:Localization.Text("Screen not shared"));
    internal string SetupSummary
    {
        get
        {
            string listening=Localization.Text("Realtime provider"),speaking=Localization.Text("Realtime provider");var local=Options.LocalVoice;
            if(local.Enabled)
            {
                if(local.Managed){try{listening=AssistantOwnSpeech.Asr(local).Name;speaking=AssistantOwnSpeech.Tts(local).Name;}catch{listening=Localization.Text("Model files need attention");speaking=Localization.Text("Open Voice setup");}}
                else{listening=local.AsrModel;speaking=Localization.Text(local.TtsEngine);}
            }
            return Localization.Text("AI replies: ")+(Provider?.Name??Localization.Text("Not configured"))+Localization.Text("\nListening: ")+listening+Localization.Text("\nSpeaking: ")+speaking+"\n"+CaptureSummary;
        }
    }
}
