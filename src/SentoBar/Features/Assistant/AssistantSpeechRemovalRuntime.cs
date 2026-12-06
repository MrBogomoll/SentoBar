using System.Threading.Tasks;

namespace SentoBar;

internal sealed partial class AssistantRuntime
{
    internal Task<bool> UninstallWakeSpeechModel()
        =>Speech.UninstallWakeModel(async()=>
        {
            if(Options.WakeWord.Enabled)
            {
                Options.WakeWord.Enabled=false;
                try{app.Store.Save("assistant",Options);}
                catch{Options.WakeWord.Enabled=true;throw;}
            }
            PauseWake();
            WakeStatus=Localization.Text(!Options.VoiceInputEnabled?VoiceInputOff:"Wake word is off. Microphone stays off until you start voice.");
            Notify();
            await wakeClosing;
        });

    internal Task<bool> UninstallSpeechModel(string id,bool tts)
        =>SpeechCheckBusy?Task.FromResult(false):Speech.UninstallModel(id,tts,async()=>
        {
            if(VoiceActive || WakeArmed || Speech.ModelInUse(Options.LocalVoice,id,tts))
            {
                StopVoiceForConfiguration();
                await WaitForMicrophoneRelease();
            }
            // Keep the selected local mode and IDs. Readiness detects missing
            // weights, so removal never silently switches the user to cloud voice.
        });
}
