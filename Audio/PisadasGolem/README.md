# Pisadas de los guardianes

Los tres WAV son variaciones originales del mismo paso. Se escucha el peso al apoyar, el crujido de la raíz y las piedras que se desprenden. Son mono, PCM de 24 bits a 48 kHz, con picos de −5 dBFS. Conservá el inicio y la cola de cada archivo.

## Conectar en Wwise

1. En la jerarquía de los guardianes, importá los tres archivos a un **Random Container**. Usá **Step**, una sola variante por disparo, sin bucle y evitando repetir la última.
2. Creá el evento **`Play_Pisada_Golem`** con una acción **Play** dirigida al contenedor. Incluí el evento y su audio en **`SB_IA`**.
3. Como punto de partida, ubicá el sonido en 3D con atenuación suave desde los 3 m y un alcance de 25 m. Probá −3 dB de volumen y una variación de tono de ±35 cents. Si tapa la música, bajá primero el volumen del contenedor.
4. Generá `SB_IA` para Windows y volvé a entrar en Play en Unity. En el Profiler debería aparecer un `Play_Pisada_Golem` por apoyo, emitido por el guardián. No hace falta agregar componentes ni eventos a los clips.

Mientras el banco cargado no incluya ese evento, Unity usa `Play_Pasos` con `Superficie = Pasos_Piedra` en el propio guardián. Los contactos siguen los cuadros 9 y 81 de los tres ciclos de caminata, incluso cuando cambia la velocidad o el camino dobla.

## Qué cambiaba el sonido de los encuentros

La acción aleatoria de un segundo se superponía con la voz de Nara desde el primer instante y con la de Aren después de 0,3 s. También sonaba al empezar a caminar. Ahora acompaña el esfuerzo al despertar, levantarse, abrir el paso y volver a descansar. La charla deja 2,05 s para las voces, cuya última sílaba llega aproximadamente a 1,98 s, y separa el cambio de página del inicio de la voz siguiente.

Si todavía percibís saltos de nivel entre acciones, compará `Golem acción 1` y `Golem Accion 3` en solo. Medí −24,8 y −17,5 dBFS RMS, respectivamente. Probaría subir 2 dB la primera y bajar 2 dB la tercera y la cuarta, escuchando después el conjunto con el ambiente.
