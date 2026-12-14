# Iluminación manual de inspección

En **Equipo → Conexiones → PLC → Lámparas de inspección**, **Encender** mantiene encendidas las tres lámparas y **Apagar** libera la petición manual. Si una cámara necesita luz para una captura, su petición automática continúa hasta que termina. El indicador lee del PLC las salidas activas. La instalación no proporciona una medida óptica del encendido.

## Preparar el proyecto en TIA Portal V20

1. Abra una copia del proyecto vigente. Compruebe que DB161 está libre o ya corresponde a `DB_ManualLights`.
2. Importe `Program blocks/DB_ManualLights.xml` como DB161 con acceso estándar. Añada `Program blocks/FC_ManualLights.scl` como fuente externa y genere el bloque.
3. En `02_Activaciones`, sustituya únicamente la última red que escribe `Luz_Cam1`, `Luz_Cam2` y `Luz_Cam3` por una llamada incondicional a `FC_ManualLights`. El export de este directorio ya contiene la llamada. Para otras versiones, `tools/Set-PlcManualLightsNetwork.ps1 -InputPath <export-actual.xml> -OutputPath <export-modificado.xml>` genera una copia a partir del propio export y reconoce la red de junio y julio del laboratorio. El proyecto de julio tiene una temporización de disparo distinta de la de junio.
4. Compile los bloques en la copia y revise la comparación antes de la carga en la CPU. El inspector habilita los botones cuando el PLC conectado confirma que ejecuta la lógica de iluminación. El modo **Simulation** permite probar los botones sin conectar a la celda.

## Interfaz DB161

| Dirección | Escritor | Contenido |
|---|---|---|
| DBW0 | PLC | Firma `16#4C31` que publica el FC al ejecutarse. Arranca a cero. |
| DBB2 | Aplicación | Petición manual mantenida. 1 enciende las tres lámparas y 0 libera el mando. |
| DBB3 | PLC | Máscara de salidas. Los bits 0, 1 y 2 corresponden respectivamente a `Luz_Cam1` (%Q0.0), `Luz_Cam2` (%Q0.3) y `Luz_Cam3` (%Q0.1). |

La aplicación escribe únicamente DBB2 al pulsar un botón. El PLC conserva las dos peticiones automáticas por lámpara y arbitra cada salida individualmente. Cerrar el inspector o desconectarlo deja vigente la última petición en la CPU. Para devolver el mando al ciclo, pulse **Apagar** antes de desconectar.
