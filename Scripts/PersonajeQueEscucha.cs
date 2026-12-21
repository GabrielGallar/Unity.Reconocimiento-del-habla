using System;
using System.Collections;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

//Local
using Whisper;

public class PersonajeQueEscucha : MonoBehaviour
{
    // ===== AJUSTES (se rellenan en el inspector) =====
    [Header("Servidor de IA")]
    public string urlChat = "http://gpu1.esit.ull.es:4000/v1/chat/completions";
    public string modeloChat = "ollama/llama3.1:8b";
    public string claveApi = "sk-1234";

    [Header("Personajes")]
    public Personalidad[] personalidades;
    public int actual = 0;
    public Renderer personaje;
    public TMP_Text textoPersonaje;
    public TMP_Text textoJugador;

    //LOCAL
    [Header("Whisper local")]
    public WhisperManager whisper;

    // ===== FORMATOS JSON que enviamos y recibimos =====
    //Personalidades
    [Serializable] public class Personalidad { public string nombre; [TextArea(2, 4)] public string descripcion; [TextArea(1, 3)] public string tono; }

    [Serializable] class Mensaje { public string role; public string content; }
    [Serializable] class PeticionChat { public string model; public float temperature; public Mensaje[] messages; }
    [Serializable] class Opcion { public Mensaje message; }
    [Serializable] class RespuestaChat { public Opcion[] choices; }
    [Serializable] class Intencion { public string intencion; public string respuesta; }

    AudioClip grabacion;      // el audio mientras grabamos
    bool ocupado;             // true mientras se procesa un turno
    string fraseJugador;      // resultado de la Parte 1
    string respuestaModelo;   // resultado de la Parte 3

    string Instrucciones()
    {
        var p = personalidades[actual];
        return p.descripcion + "\n" +
            "Responde SOLO con un JSON con dos campos:\n" +
            "- \"intencion\": lo que quiere el jugador. Elige una de estas: saludar, presentarse, " +
            "saltar, girar, ponerse_rojo, ponerse_azul, despedirse, otra.\n" +
            "- \"respuesta\": lo que le dices al jugador, en español, en una o dos frases cortas, " +
            "con tono " + p.tono + ".\n" +
            "Ejemplo: {\"intencion\": \"saludar\", \"respuesta\": \"...\"}";
    }

    void Start()
    {
        textoJugador.text = "";
        textoPersonaje.text = "¡Hola! Mantén pulsada la barra espaciadora y háblame.";
    }

    void Update()
    {
        // Cambiar de personaje con las teclas 1, 2, 3
        if (!ocupado && grabacion == null) 
        {
            for (int n = 0; n < personalidades.Length && n < 9; n++)
                if (TeclaNumero(n)) CambiarPersonalidad(n);
        }
        // Pulsar: empieza a grabar (16.000 muestras/s, máximo 30 s)
        if (EspacioPulsado() && !ocupado && grabacion == null)
        {
            grabacion = Microphone.Start(null, false, 30, 16000);
            textoJugador.text = "(Escuchando...)";
        }
        // Soltar: empieza el turno de conversación
        else if (EspacioSoltado() && grabacion != null)
        {
            StartCoroutine(Conversar());
        }
    }

    // ===== EL TURNO COMPLETO: las cuatro partes en orden =====
    IEnumerator Conversar()
    {
        ocupado = true;
        fraseJugador = null;
        respuestaModelo = null;

        // Parte 1: transcripción
        textoJugador.text = "(Transcribiendo...)";
        float[] muestras = TerminarGrabacion(out int frecuencia);
        yield return Transcribir(muestras, frecuencia);
        if (string.IsNullOrWhiteSpace(fraseJugador))
        {
            textoJugador.text = "";
            textoPersonaje.text = "No te he oído bien. ¿Puedes repetirlo?";
            ocupado = false;
            yield break;
        }
        textoJugador.text = "Tú: " + fraseJugador;

        // Parte 2: construcción del prompt
        string prompt = ConstruirPrompt(fraseJugador);

        // Parte 3: obtención de la respuesta
        textoPersonaje.text = "(Pensando...)";
        yield return ObtenerRespuesta(prompt);

        // Parte 4: identificación de la intención
        Intencion intencion = IdentificarIntencion(respuestaModelo);
        Actuar(intencion);

        ocupado = false;
    }

    // ===== PARTE 1: TRANSCRIPCIÓN =====
    IEnumerator Transcribir(float[] muestras, int frecuencia)
    {
        var tarea = whisper.GetTextAsync(muestras, frecuencia, 1);   // 1 canal (mono)
        yield return new WaitUntil(() => tarea.IsCompleted);

        if (tarea.IsFaulted)
            Debug.LogError("Error de Whisper: " + tarea.Exception);
        else if (tarea.Result != null)
            fraseJugador = tarea.Result.Result.Trim();
    }

    // ===== PARTE 2: CONSTRUCCIÓN DEL PROMPT =====
    string ConstruirPrompt(string frase)
    {
        var prompt = new PeticionChat
        {
            model = modeloChat,
            temperature = 0.7f,   // algo de variedad, como en el ejercicio previo
            messages = new[]
            {
                new Mensaje { role = "system", content = Instrucciones() },  // quién es el personaje
                new Mensaje { role = "user",   content = frase }           // qué ha dicho el jugador
            }
        };
        return JsonUtility.ToJson(prompt);   // lo convertimos en texto JSON para enviarlo
    }

    // ===== PARTE 3: OBTENCIÓN DE LA RESPUESTA =====
    IEnumerator ObtenerRespuesta(string prompt)
    {
        using (var peticion = new UnityWebRequest(urlChat, "POST"))
        {
            peticion.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(prompt));
            peticion.downloadHandler = new DownloadHandlerBuffer();
            peticion.SetRequestHeader("Content-Type", "application/json");
            peticion.SetRequestHeader("Authorization", "Bearer " + claveApi);

            yield return peticion.SendWebRequest();   // esperamos al modelo

            if (peticion.result == UnityWebRequest.Result.Success)
                respuestaModelo = JsonUtility.FromJson<RespuestaChat>(peticion.downloadHandler.text).choices[0].message.content;
            else
                Debug.LogError("Error del chat: " + peticion.error);
        }
    }

    // ===== PARTE 4: IDENTIFICACIÓN DE LA INTENCIÓN =====
    Intencion IdentificarIntencion(string texto)
    {
        Intencion i = null;
        try
        {
            // Nos quedamos con lo que hay entre la primera { y la última }
            int inicio = texto.IndexOf('{'), fin = texto.LastIndexOf('}');
            i = JsonUtility.FromJson<Intencion>(texto.Substring(inicio, fin - inicio + 1));
        }
        catch { }

        // Si el modelo no devolvió un JSON válido, usamos una respuesta por defecto
        if (i == null || string.IsNullOrEmpty(i.respuesta))
            i = new Intencion { intencion = "otra", respuesta = "Perdona, no te he entendido." };
        return i;
    }

    void Actuar(Intencion i)
    {
        switch (i.intencion)
        {
            case "saltar":       StartCoroutine(Saltar());                break;
            case "ponerse_rojo": personaje.material.color = Color.red;  break;
            case "ponerse_azul": personaje.material.color = Color.blue; break;
            case "girar":        StartCoroutine(Girar());                 break;
        }
        textoPersonaje.text = i.respuesta;
    }

    void CambiarPersonalidad(int n)
    {
        actual = n;
        textoJugador.text = "";
        textoPersonaje.text = "Ahora hablas con " + personalidades[n].nombre + ". Mantén espacio y háblale.";
    }

    // ===== FUNCIONES DE AYUDA =====

    // Para el micrófono y devuelve lo grabado como archivo WAV
    float[] TerminarGrabacion(out int frecuencia)
    {
        int n = Mathf.Max(Microphone.GetPosition(null), 1);
        float[] datos = new float[n];
        grabacion.GetData(datos, 0);
        frecuencia = grabacion.frequency;
        Microphone.End(null);
        Destroy(grabacion);
        grabacion = null;
        return datos;
    }

    IEnumerator Saltar()
    {
        Vector3 inicio = personaje.transform.position;
        for (float t = 0; t < 0.5f; t += Time.deltaTime)
        {
            personaje.transform.position = inicio + Vector3.up * Mathf.Sin(t / 0.5f * Mathf.PI) * 1.5f;
            yield return null;
        }
        personaje.transform.position = inicio;
    }

    IEnumerator Girar()
    {
        Transform t = personaje.transform;
        Quaternion inicio = t.rotation;
        for (float s = 0; s < 0.5f; s += Time.deltaTime)
        {
            t.rotation = inicio * Quaternion.Euler(0, s / 0.5f * 360f, 0);
            yield return null;
        }
        t.rotation = inicio;
    }

    // Barra espaciadora, con el sistema de entrada nuevo o el clásico
    static bool EspacioPulsado()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Space);
#endif
    }

    static bool EspacioSoltado()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.spaceKey.wasReleasedThisFrame;
#else
        return Input.GetKeyUp(KeyCode.Space);
#endif
    }

    //Tecleo de números
    static bool TeclaNumero(int n)
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current[(Key)((int)Key.Digit1 + n)].wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Alpha1 + n);
#endif
    }
}
