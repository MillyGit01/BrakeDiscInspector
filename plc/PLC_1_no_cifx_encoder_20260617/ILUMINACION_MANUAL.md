# Iluminación manual de inspección

En **Equipo → Conexiones → PLC → Lámparas de inspección**, cada botón activa o libera la petición manual de una lámpara. Se pueden combinar varias. **Apagar todas** devuelve las tres al control del ciclo. Cerrar el inspector o desconectarlo deja vigente la última petición en la CPU.

La indicación de salida procede del PLC. Si alguna cámara necesita luz para una captura, la salida correspondiente continúa activa hasta que termine la petición automática. Para comprobar el encendido físico, observe la lámpara.

## Proyecto completo del laboratorio

En TIA Portal V20, use **Proyecto → Recuperar** con [Celda-lamparas-individuales.zap20](../TIA_Portal_V20/Celda-lamparas-individuales.zap20). Este archivo contiene la configuración de red de la celda y el control individual de las tres lámparas probado el 15 de diciembre de 2026. Para actualizar solo la iluminación en un proyecto existente, siga los pasos de la sección siguiente.

La huella SHA-256 del archivo es `4B5144396A93AF5B159DC0DED7533A12E509B917A523594395350A5144C859B4`.

## Actualizar el laboratorio en TIA Portal V20

1. Abra una copia del proyecto vigente y guarde el FC anterior para poder volver atrás. En el proyecto del laboratorio, `02_Activaciones` (FC20) llama a `FC_ManualLights` (FC3). Compruebe los nombres y los números en el proyecto abierto y la distribución de DB161 indicada abajo.
2. Genere `FC_ManualLights` desde la fuente externa `Program blocks/FC_ManualLights.scl`, conservando su número de bloque. Compile y compare la función y su llamada desde `02_Activaciones`. El DB existente es compatible.
3. Con la celda parada y el automático inhibido, libere la petición manual y verifique **DB161.DBB2 = 0** antes de sustituir el FC. El valor antiguo 1 encendía las tres lámparas y la versión nueva lo interpreta como la lámpara 1. Desconecte los clientes antiguos antes de cargar.
4. Cargue los cambios verificados del software de iluminación y compruebe que DB161.DBW0 pasa a `16#4C32` al ejecutarse el bloque. Con el FC antiguo (`16#4C31`), el inspector actualizado permite consultar las salidas y usar **Apagar todas**. El control individual requiere la firma nueva.
5. Si necesita volver atrás, libere las peticiones, confirme de nuevo DB161.DBB2 = 0 y restaure el FC anterior y su versión del inspector.

### Primera instalación en un proyecto sin iluminación manual

Si DB161 está libre, importe `Program blocks/DB_ManualLights.xml` con acceso estándar y genere el FC desde la fuente SCL. En la última red de `02_Activaciones`, sustituya las tres bobinas de luz por una llamada incondicional al FC. El export de este directorio ya contiene la llamada. En otras versiones, `tools/Set-PlcManualLightsNetwork.ps1 -InputPath <export-actual.xml> -OutputPath <export-modificado.xml>` genera una copia a partir del export vigente y conserva las temporizaciones de disparo propias del proyecto. Compile y revise la comparación antes de cargar.

## Interfaz DB161

| Dirección | Escritor | Contenido |
|---|---|---|
| DBW0 | PLC | Firma `16#4C32` que publica el FC al ejecutarse. Arranca a cero. |
| DBB2 | Aplicación | Máscara de peticiones manuales. Los bits 0, 1 y 2 corresponden a las lámparas 1, 2 y 3. Los bits 3 a 7 están reservados a cero. |
| DBB3 | PLC | Máscara de salidas. Los bits 0, 1 y 2 corresponden respectivamente a `Luz_Cam1` (%Q0.0), `Luz_Cam2` (%Q0.3) y `Luz_Cam3` (%Q0.1). |

Cada botón individual escribe su bit en DB161.DBX2.0, DBX2.1 o DBX2.2. **Apagar todas** escribe cero en DBB2. Si el FC encuentra un bit reservado activo, ignora las peticiones manuales durante ese ciclo. Cada salida sigue atendiendo las dos peticiones automáticas de las cámaras.

## Comprobación

En **Simulation** o en una prueba supervisada sin capturas, parta de todas apagadas y compruebe la secuencia siguiente. Sin demanda automática, DBB2 y DBB3 deben coincidir.

| Acción | Valor decimal esperado | Lámparas activas |
|---|---|---|
| Encender 1 | 1 | 1 |
| Encender 3 | 5 | 1 y 3 |
| Apagar 1 | 4 | 3 |
| Encender 2 | 6 | 2 y 3 |
| Apagar 3 | 2 | 2 |
| Apagar todas | 0 | Ninguna |

En simulación, active una petición automática y compruebe que **Apagar todas** deja DBB2 a cero y mantiene en DBB3 las salidas solicitadas por el ciclo. Al finalizar la captura, esas salidas deben volver a cero.
