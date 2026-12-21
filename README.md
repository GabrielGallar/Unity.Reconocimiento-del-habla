# Unity.Reconocimiento-del-habla
Esta es la práctica de "Interfaces Naturales" de la asignatura "Interfaces Inteligentes"

## Hitos de PersonajeQueEscucha.cs

### Whisper local (sustituir el servidor remoto):
- Añadido using Whisper y el campo public WhisperManager whisper con su [Header("Whisper local")].
- Eliminados urlWhisper, modeloWhisper, la clase RespuestaWhisper y la función ConvertirAWav, que ya no hacen falta.
- Transcribir reescrita: ahora llama a whisper.GetTextAsync(muestras, frecuencia, 1) y espera con WaitUntil a que termine la tarea.
- TerminarGrabacion(out int frecuencia) ahora devuelve las muestras (float[]) en lugar de un WAV en bytes.
- Conversar adaptada a la nueva firma: float[] muestras = TerminarGrabacion(out int frecuencia);.
- Resultado comprobado: la transcripción funciona, porque el error que te sale ahora ya es del chat y no de Whisper.
  
### Nueva intención "girar"
- Añadida girar a la lista de intenciones de las instrucciones (ahora generadas en Instrucciones()).
- Añadido el case "girar" en el switch de Actuar.
- Creada la corrutina Girar(), que da una vuelta completa sobre el eje Y en 0,5 segundos y restaura la rotación original.

### Otra personalidad
- Creada la clase serializable Personalidad con nombre, descripcion y tono.
- Sustituido el campo instrucciones por el array personalidades y el índice actual, editables en el Inspector.

<img width="607" height="576" alt="Captura de pantalla 2026-12-21 142856" src="https://github.com/user-attachments/assets/ccb42b09-6324-4c73-a1dc-86b8d936de0a" />

- Creada Instrucciones(), que construye el prompt de sistema a partir de la personalidad activa, manteniendo fijos el formato JSON y la lista de intenciones.
- ConstruirPrompt ahora usa Instrucciones() en el mensaje system.
- Cambio de personaje en ejecución con las teclas 1, 2, 3 (TeclaNumero y CambiarPersonalidad), solo cuando no se está grabando ni procesando un turno.
