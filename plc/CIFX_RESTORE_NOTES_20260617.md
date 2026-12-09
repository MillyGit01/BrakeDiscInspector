# CIFX restore notes - BrakeDiscInspector PLC

Fecha: 2026-06-17

Este documento resume como estaba referenciada la tarjeta/dispositivo CIFX en el programa de PLC antes de quitarla, para poder reconectarla mas adelante sin perder el mapa de senales ni el handshake antiguo de camara.

## Fuentes usadas

- Export original del PLC indicado por el usuario:
  - `C:\Users\corre\Desktop\Proyectos\Cuarto Vision\Programa_PLC\Workspace_1\PLC_1.zip`
- Copia extraida para inspeccion:
  - `C:\Users\corre\Documents\BrakeDiscInspector 2\.codex_tmp\PLC_1_zip_inspect_20260611\PLC_1`
- Capturas de TIA Portal compartidas en la conversacion.

Importante: `PLC_1.zip` contiene bloques, tags y tipos, pero no contiene toda la configuracion hardware de TIA Portal. Por eso este documento conserva con precision las direcciones absolutas usadas por el programa, pero la IP exacta, nombre PROFINET y submodulos GSDML de la CIFX deben verificarse en el proyecto TIA completo o en las propiedades online del dispositivo.

## Datos TIA Portal conocidos

Datos confirmados por XML exportado:

| Campo | Valor |
|---|---|
| Engineering version exportada | `V20` |
| PLC exportado | `PLC_1` |
| Bloques HMI/PC | `PC_PLC` y `PLC_PC` |

Datos vistos en capturas de TIA Portal:

| Campo | Valor visto |
|---|---|
| Proyecto / vista | `Mesa Giratoria Laboratorio_V18_160426_V20` |
| CPU | `PLC_1 [CPU 1212C DC/DC/Rly]` |
| Referencia CPU | `6ES7 212-1HE40-0XB0` |
| Firmware CPU | `V4.6` |
| IP PLC vista en TIA | `192.168.0.1` |
| MAC PLC vista en frontal | `4C-E7-05-36-39-98` |
| Signal Board encoder actual | `SB 1221 DC 200 kHz DI 4x5VDC` |
| Referencia Signal Board | `6ES7 221-3AD30-0XB0` |
| Entrada encoder/HSC vista | `I1000...I1003` |

Dispositivos PROFINET vistos en TIA/online access:

| Dispositivo | IP vista | Nota |
|---|---:|---|
| `plc_1` | `192.168.0.1` | CPU S7-1200 |
| `atv320` | `192.168.0.2` | Variador |
| `cifxrepns` | `192.168.0.3` | CIFX RE/PNS, probable dispositivo a restaurar |
| `ur10-a` | `192.168.0.150` | Robot UR |
| `ur10-b` | `192.168.0.151` | Robot UR |

En la captura de arbol TIA aparecia:

- `Distributed I/O`
- `PROFINET IO-System`
- `ATV320`
- `cifxrepns [CIFX RE/PN...]`
- `ur10-a [V1.0]`
- `ur10-b [V1.0]`
- Tambien aparecia en `Ungrouped devices` como `cifxrepns [CIFX RE/PNS V4.5.0.0 - V4.x]`.

## Configuracion CIFX que hay que conservar

Nombre visto en TIA:

- `cifxrepns`
- Tipo visto: `CIFX RE/PNS V4.5.0.0 - V4.x`
- IP vista: `192.168.0.3`

## Firmware/version y bytes de intercambio

Firmware/version confirmados o visibles:

| Elemento | Valor | Confianza |
|---|---|---|
| CPU S7-1200 | Firmware `V4.6` | Confirmado por captura TIA |
| TIA Portal / export | Engineering version `V20` | Confirmado por XML |
| CIFX | `CIFX RE/PNS V4.5.0.0 - V4.x` | Visto en captura TIA; no es lectura directa de firmware interno |

Bytes de intercambio CIFX usados por el programa:

| Sentido | Inicio | Fin usado | Bytes minimos usados | Senales cubiertas |
|---|---:|---:|---:|---|
| CIFX -> PLC inputs | `IB540` | `IB542` | `3 bytes` | `Cortex_Ready`, `Life_bit_Cortex`, `TriggerAck_*`, `InspectionComplete_*`, `AcquisitionError_*` |
| PLC -> CIFX outputs | `QB301` | `QB305` | `5 bytes` | `TRIGGER_CAM1`, `ResetCam1`, `TRIGGER_CAM2`, `ResetCam2`, `Num_programa` |

Esto es el numero minimo de bytes que el codigo referencia por direcciones absolutas. El tamano total configurado en el hardware GSDML de la CIFX puede ser mayor; ese dato no aparece en `PLC_1.zip` y debe comprobarse en TIA en las propiedades de los submodulos de `cifxrepns`.

### Sobre la duda de 32 bytes

No se puede confirmar desde el export si la CIFX estaba configurada como modulo de `32 bytes` de intercambio. El programa solo demuestra que usaba como minimo:

- `3 bytes` de entrada: `IB540`, `IB541`, `IB542`.
- `5 bytes` de salida: `QB301`, `QB302`, `QB303`, `QB304`, `QB305` por rango, aunque las senales declaradas estan en `Q301`, `Q302` y `QB305`.

Si en TIA Portal aparece un submodulo CIFX de `32 bytes IN` y/o `32 bytes OUT`, es perfectamente compatible con lo visto: el programa podria estar usando solo una parte de esos 32 bytes. En Siemens, un `WORD` son `2 bytes`; `32 bytes` equivalen a `16 WORDS`, no a un word.

Para restaurar sin romper el codigo, lo que manda no es tanto el tamano total del modulo, sino que las direcciones absolutas queden dentro del area configurada:

- Si el modulo de entradas es `32 bytes`, debe cubrir `I540.0` a `I542.6`; lo mas directo seria inicio `IB540`.
- Si el modulo de salidas es `32 bytes`, debe cubrir `Q301.0`, `Q302.2` y `QB305`; lo mas directo seria inicio `QB301`, salvo que en el proyecto TIA original se vea otro inicio que tambien cubra esas direcciones.

La parte mas importante para que el programa antiguo vuelva a funcionar es conservar estas direcciones absolutas:

| Zona | Rango minimo usado por codigo |
|---|---|
| Entradas CIFX/Cortex | `IB540`, `IB541`, `IB542` |
| Salidas CIFX/Cortex | `QB301`, `QB302`, `QB305` |

Si se vuelve a crear el dispositivo en TIA, configura el area de entradas de proceso para que cubra al menos `I540.0` a `I542.6`, y el area de salidas para que cubra al menos `Q301.0` a `QB305`. Si TIA obliga a areas continuas, usa como minimo:

- Entradas: start `I540`, length `3 bytes`.
- Salidas: start `Q301`, length `5 bytes`.

Si el GSDML de la CIFX reparte datos en submodulos separados, asigna los submodulos de manera que las senales queden exactamente en las direcciones de las tablas siguientes.

## Mapa de entradas CIFX

Tabla origen: `PLC tags\CAMARA_CIFX.xml`

| Direccion | Tipo | Tag | Uso probable |
|---|---|---|---|
| `%I540.0` | Bool | `Cortex_Ready` | Estado de comunicacion/listo del sistema Cortex/CIFX |
| `%I540.1` | Bool | `Life_bit_Cortex` | Bit de vida Cortex/CIFX |
| `%I541.5` | Bool | `InspectionComplete_Cam1` | Fin de inspeccion/cambio de estado de Cam1 |
| `%I542.5` | Bool | `InspectionComplete_Cam2` | Fin de inspeccion/cambio de estado de Cam2 |
| `%I542.6` | Bool | `AcquisitionError_Cam2` | Error de adquisicion Cam2 |

Tabla origen: `PLC tags\Tabla de variables estandar.xml`

| Direccion | Tipo | Tag | Uso probable |
|---|---|---|---|
| `%I541.0` | Bool | `TriggerAck_Est00` | Ack de trigger estacion 00 |
| `%I541.1` | Bool | `InspectionComplete_Est00` | Fin inspeccion estacion 00 |
| `%I541.4` | Bool | `TriggerAck_Cam1` | Ack trigger Cam1 |
| `%I541.6` | Bool | `AcquisitionError_Cam1` | Error adquisicion Cam1 |
| `%I542.0` | Bool | `TriggerAck_Est01` | Ack de trigger estacion 01 |
| `%I542.1` | Bool | `InspectionComplete_Est01` | Fin inspeccion estacion 01 |
| `%I542.4` | Bool | `TriggerAck_Cam2` | Ack trigger Cam2 |

## Mapa de salidas CIFX

Tabla origen: `PLC tags\Salidas.xml`

| Direccion | Tipo | Tag | Uso |
|---|---|---|---|
| `%Q301.0` | Bool | `TRIGGER_CAM1` | Pulso de disparo Cam1 hacia CIFX/Cortex |
| `%Q302.0` | Bool | `TRIGGER_CAM2` | Pulso de disparo Cam2 hacia CIFX/Cortex |
| `%QB305` | Byte | `Num_programa` | Numero/programa/receta enviado hacia CIFX/Cortex |

Tabla origen: `PLC tags\Tabla de variables estandar.xml`

| Direccion | Tipo | Tag | Uso |
|---|---|---|---|
| `%Q301.2` | Bool | `ResetCam1` | Reset Cam1 hacia CIFX/Cortex |
| `%Q302.2` | Bool | `ResetCam2` | Reset Cam2 hacia CIFX/Cortex |

## Senales antiguas o secundarias que aparecian en tags

Tabla origen: `PLC tags\Entradas.xml`

Estas senales aparecian en la tabla de entradas, pero no son el mapa principal CIFX `I540/I541/I542`. Tratalas como legado o alias de otra etapa del proyecto:

| Direccion | Tipo | Tag |
|---|---|---|
| `%I301.0` | Bool | `Foto_hecha_Cam1` |
| `%I138.0` | Bool | `Foto_hecha_Cam2` |
| `%I301.1` | Bool | `Inspeccion_realizada_Cam1` |
| `%I138.1` | Bool | `Inspeccion_realizada_Cam2` |

## Handshake antiguo de camaras

### Camara 1

Bloque principal: `Program blocks\02_Activaciones.xml`

Flujo:

1. `PC_PLC.Trigger1` activaba `DB_Activaciones.Marcha_Foto_1`.
2. `Marcha_Foto_1` lanzaba la iluminacion de Cam1.
3. Se aplicaba espera de luz con `DB_Activaciones.Espera_Luz_Cam_1`, valor `T#300MS`.
4. Se generaba un pulso de trigger con `DB_Activaciones.TimerPulsoTrigger_Cam1`, valor `T#100MS`.
5. El pulso terminaba en la salida fisica/logica `TRIGGER_CAM1` (`%Q301.0`).
6. La luz se mantenia/apagaba con `DB_Activaciones.DelayApagadoLuz_Cam1`, valor `T#500MS`.
7. El retorno esperado era `InspectionComplete_Cam1` (`%I541.5`).
8. El PLC comparaba `InspectionComplete_Cam1` contra `DB_Activaciones.MemInspectionCompleteCam1_Anterior`.
9. Al detectar cambio, se generaba `DB_Activaciones.AckCambioCam1`.
10. `AckCambioCam1` alimentaba `FB_AutoCam1_360` para avanzar la secuencia.

Error de adquisicion asociado:

- `AcquisitionError_Cam1` (`%I541.6`) entraba en `FB_AutoCam1_360` desde `Main.xml`.

### Camara 2

Bloque principal: `Program blocks\02_Activaciones.xml`

Flujo:

1. `DB_Activaciones.Marcha_Foto_2` iniciaba la captura de Cam2.
2. Retardo previo a trigger: `DB_Activaciones.RetardoTriggerCam2`, valor `T#200MS`.
3. Pulso de trigger: `Pulso_Trigger_Cam2`, valor `T#100MS`.
4. Salida de trigger: `TRIGGER_CAM2` (`%Q302.0`).
5. Pulso de iluminacion relacionado: `PulsoLuzCam3Cam2`, valor `T#400MS`.
6. Retorno esperado: `InspectionComplete_Cam2` (`%I542.5`).
7. El PLC comparaba `InspectionComplete_Cam2` contra `DB_Activaciones.MemInspectionCompleteCam2_Anterior`.
8. Al detectar cambio, generaba `DB_Activaciones.AckCambioCam2`.

Error asociado:

- `AcquisitionError_Cam2` (`%I542.6`) existia en la tabla `CAMARA_CIFX`.

### Programa/receta hacia CIFX

`Num_programa` estaba en `%QB305`.

En `02_Activaciones.xml` aparece logica que movia valor `1` hacia `Num_programa` en redes relacionadas con `PC_PLC.Trigger3` y/o estados de captura. La semantica exacta de receta/programa debe confirmarse en TIA, pero para restaurar compatibilidad es importante mantener `%QB305`.

## Bloques que dependian de CIFX

| Bloque | Dependencia CIFX |
|---|---|
| `02_Activaciones.xml` | Generacion de `TRIGGER_CAM1`, `TRIGGER_CAM2`, lectura de `InspectionComplete_Cam1`, `InspectionComplete_Cam2`, gestion de `AckCambioCam1/2`, escritura de `Num_programa`. |
| `03_Alarmas.xml` | Usa `Cortex_Ready` para `DB_Alarmas.Error_Comunicacion_Camara`. |
| `Main.xml` | Llama a `FB_AutoCam1_360` usando `DB_Activaciones.AckCambioCam1` y `AcquisitionError_Cam1`. |
| `FC_Diag_AutoCam1_360.scl` | Espeja y cuenta flancos de `TRIGGER_CAM1`, `TRIGGER_CAM2`, `InspectionComplete_Cam1`, `InspectionComplete_Cam2`, `AcquisitionError_Cam1`. |
| `DB_Diag_AutoCam1_360.xml` | Guarda los contadores/estados de diagnostico anteriores. |

## Alarma de comunicacion antigua

Bloque: `Program blocks\03_Alarmas.xml`

Senal principal:

- `Cortex_Ready` (`%I540.0`)

Temporizadores:

- `DB_Alarmas.Tiempo_Error_Comunicacion_1`, `T#5s`
- `DB_Alarmas.Tiempo_Error_Comunicacion_2`, `T#5s`

Salida de alarma:

- `DB_Alarmas.Error_Comunicacion_Camara`

Reset:

- `DB_Movimiento_Giro.Reset_Fallos`

Nota: en el export original aparece logica tanto con `Cortex_Ready` como con su condicion negada alimentando temporizadores de 5 s hacia la misma alarma. Antes de restaurarlo conviene revisarlo visualmente en TIA, porque puede ser intencionado como vigilancia de bit de vida, o puede ser una logica antigua poco clara.

## Diagnostico antiguo util

Bloque: `Program blocks\FC_Diag_AutoCam1_360.scl`

Campos utiles para watch table:

- `DB_Diag_AutoCam1_360.TriggerCam1Out`
- `DB_Diag_AutoCam1_360.TriggerCam2Out`
- `DB_Diag_AutoCam1_360.InspectionCompleteRawCam1`
- `DB_Diag_AutoCam1_360.InspectionCompleteCam1`
- `DB_Diag_AutoCam1_360.InspectionCompleteCam2`
- `DB_Diag_AutoCam1_360.AcquisitionErrorCam1`
- `DB_Diag_AutoCam1_360.AckCambioCam1`
- `DB_Diag_AutoCam1_360.AckCambioCam2`
- `DB_Diag_AutoCam1_360.CntTriggerCam1Rise`
- `DB_Diag_AutoCam1_360.CntTriggerCam1Fall`
- `DB_Diag_AutoCam1_360.CntInspectionRawRise`
- `DB_Diag_AutoCam1_360.CntInspectionRawFall`
- `DB_Diag_AutoCam1_360.CntAckCambioRise`
- `DB_Diag_AutoCam1_360.CntAckCambioFall`
- `DB_Diag_AutoCam1_360.LastDiagCode`
- `DB_Diag_AutoCam1_360.LastEventCode`

Codigos vistos en SCL:

| Codigo | Evento |
|---:|---|
| `201` | Flanco subida `TRIGGER_CAM1` |
| `202` | Flanco bajada `TRIGGER_CAM1` |
| `203` | Flanco subida raw `InspectionComplete_Cam1` |
| `204` | Flanco bajada raw `InspectionComplete_Cam1` |
| `205` | Flanco de expresion que deberia generar `AckCambioCam1` |
| `206` | Flanco subida real `AckCambioCam1` |
| `207` | Flanco bajada real `AckCambioCam1` |

## DB de comunicacion con PC/GUI

Estos DB no son la CIFX, pero son parte del flujo que acababa disparando la CIFX.

| DB | Archivo | Uso |
|---|---|---|
| `PC_PLC` | `Program blocks\HMI\PC_PLC.xml` | Comandos desde PC/HMI al PLC. Incluye `Trigger1`, `Trigger2`, `Trigger3`, `GIRO`, etc. |
| `PLC_PC` | `Program blocks\HMI\PLC_PC.xml` | Estados desde PLC hacia PC/HMI. Incluye `InspectionComplete_Cam1`, `InspectionComplete_Cam2`, `TriggerAck_Cam1`, `TriggerAck_Cam2`, `RESERVA5`, `RESERVA6`, etc. |

Relacion con CIFX:

- `PC_PLC.Trigger1` iniciaba el flujo de Cam1.
- El PLC emitia `TRIGGER_CAM1` por `%Q301.0`.
- El retorno CIFX `InspectionComplete_Cam1` entraba por `%I541.5`.
- El PLC convertia ese cambio en `AckCambioCam1` y estados internos/HMI.

## Pasos para restaurar la CIFX en TIA Portal

1. Abrir el proyecto TIA completo en TIA Portal V20.
2. En `Devices & networks`, reconectar o agregar el dispositivo `cifxrepns [CIFX RE/PNS V4.5.0.0 - V4.x]`.
3. Conectarlo al `PROFINET IO-System` del `PLC_1`.
4. Restaurar nombre PROFINET de dispositivo como `cifxrepns`, salvo que el hardware real indique otro nombre.
5. Restaurar IP vista: `192.168.0.3`, si no se ha cambiado fisicamente.
6. Configurar el mapa de proceso para conservar:
   - Entradas `I540.0` a `I542.6`.
   - Salidas `Q301.0`, `Q301.2`, `Q302.0`, `Q302.2`, `QB305`.
7. Compilar hardware y software.
8. Cargar hardware al PLC si se ha modificado la configuracion PROFINET.
9. Asignar nombre PROFINET al dispositivo CIFX desde TIA si el dispositivo aparece sin nombre o con error.
10. Revisar diagnostico online hasta que `cifxrepns` quede sin error.

## Watch table recomendada para probar despues de restaurar

Entradas CIFX:

- `Cortex_Ready` `%I540.0`
- `Life_bit_Cortex` `%I540.1`
- `TriggerAck_Cam1` `%I541.4`
- `InspectionComplete_Cam1` `%I541.5`
- `AcquisitionError_Cam1` `%I541.6`
- `TriggerAck_Cam2` `%I542.4`
- `InspectionComplete_Cam2` `%I542.5`
- `AcquisitionError_Cam2` `%I542.6`

Salidas CIFX:

- `TRIGGER_CAM1` `%Q301.0`
- `ResetCam1` `%Q301.2`
- `TRIGGER_CAM2` `%Q302.0`
- `ResetCam2` `%Q302.2`
- `Num_programa` `%QB305`

Diagnostico:

- `DB_Diag_AutoCam1_360.LastDiagCode`
- `DB_Diag_AutoCam1_360.CntTriggerCam1Rise`
- `DB_Diag_AutoCam1_360.CntInspectionRawRise`
- `DB_Diag_AutoCam1_360.CntAckCambioRise`
- `DB_Alarmas.Error_Comunicacion_Camara`

## Prueba de restauracion sugerida

1. Conectar PC, PLC, ATV320, CIFX y robots en la misma red industrial.
2. En TIA, usar `Online access` y confirmar:
   - `plc_1 [192.168.0.1]`
   - `atv320 [192.168.0.2]`
   - `cifxrepns [192.168.0.3]`
   - `ur10-a [192.168.0.150]`
   - `ur10-b [192.168.0.151]`
3. Confirmar que no hay error de dispositivo en `cifxrepns`.
4. Monitorizar `Cortex_Ready` y `Life_bit_Cortex`.
5. Lanzar una captura Cam1 desde el flujo normal o forzando cuidadosamente el comando de PC/HMI.
6. Verificar que `TRIGGER_CAM1` emite un pulso de unos `100 ms`.
7. Verificar que la CIFX/Cortex cambia `InspectionComplete_Cam1`.
8. Verificar que el PLC incrementa contadores de diagnostico y genera `AckCambioCam1`.
9. Repetir con Cam2 verificando `TRIGGER_CAM2` e `InspectionComplete_Cam2`.

## Cosas que no estan en el ZIP y hay que recuperar de TIA/hardware

No se ha podido confirmar desde `PLC_1.zip`:

- GSDML exacto instalado para CIFX.
- Revision exacta del modulo/submodulos CIFX.
- Longitud total real de bytes de entrada/salida configurada en hardware.
- Si `cifxrepns` tenia device name PROFINET distinto internamente.
- Parametros especificos del dispositivo CIFX.
- Si `192.168.0.3` seguia siendo la IP real o solo la vista de una captura antigua.

Para restauracion completa, abrir el proyecto TIA original y revisar:

- `Devices & networks`
- Propiedades de `cifxrepns`
- `PROFINET interface`
- `Device name`
- `Ethernet addresses`
- `I/O addresses` de todos los submodulos
- Diagnostico online del dispositivo

## Resumen corto

La CIFX antigua estaba integrada como un dispositivo PROFINET llamado probablemente `cifxrepns`, visto con IP `192.168.0.3`. El programa no usaba un DB para la CIFX, sino direcciones absolutas de periferia:

- Entradas principales: `%I540.0`, `%I540.1`, `%I541.4`, `%I541.5`, `%I541.6`, `%I542.4`, `%I542.5`, `%I542.6`.
- Salidas principales: `%Q301.0`, `%Q301.2`, `%Q302.0`, `%Q302.2`, `%QB305`.

Para volver a conectarla, lo critico es que el dispositivo PROFINET vuelva a mapear esas mismas direcciones. Despues se pueden restaurar las redes antiguas de `02_Activaciones`, `03_Alarmas`, `Main` y `FC_Diag_AutoCam1_360`.
