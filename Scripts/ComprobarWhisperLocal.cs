using System.Threading.Tasks;
using UnityEngine;
using Whisper;
using Whisper.Utils;

public class ComprobarWhisperLocal : MonoBehaviour
{
    public WhisperManager whisper;
    public MicrophoneRecord microfono;
    public int segundos = 4;

    async void Start()
    {
        microfono.OnRecordStop += AlTerminarGrabacion;
        Debug.Log("Habla durante " + segundos + " segundos...");
        microfono.StartRecord();
        await Task.Delay(segundos * 1000);
        microfono.StopRecord();   // dispara OnRecordStop
    }

    async void AlTerminarGrabacion(AudioChunk audio)
    {
        // Espera a que el modelo termine de cargarse y transcribe
        var resultado = await whisper.GetTextAsync(audio.Data, audio.Frequency, audio.Channels);
        if (resultado != null)
            Debug.Log("Whisper (local) ha entendido: " + resultado.Result);
        else
            Debug.LogError("Whisper no ha podido transcribir. ¿Está el modelo en StreamingAssets?");
    }
}