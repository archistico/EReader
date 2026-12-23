# M3.8 — Diagnostics Foundation & Failure Taxonomy

**Stato:** M3.8 foundation, M3.9 security, M3.10 recovery, M3.11 link integrity, M3.12 crash containment e M3.13 reliability corpus VALIDATED.  
**Baseline autoritativa corrente:** M3.13 Hotfix 1 VALIDATED.  
**Gate baseline:** `M3.13 HOTFIX 1 VALIDATION PASSED`.

## Principio guida

> Un EPUB può essere illeggibile. EReader no.

M3.8 introduce il linguaggio comune con cui i boundary EReader descrivono problemi e risultati. M3.9 ha validato il defensive input hardening, M3.10 il degraded reading e M3.11 la link integrity. M3.12 usa finalmente `InternalFailure` come boundary runtime esplicito senza riclassificare il documento.

## Contratto M0.7 preservato

L'adapter EPUB continua a usare:

```text
EpubValidationStatus
  Valid
  Invalid
  Unsupported
```

`EpubPublicationValidator` continua a non catturare errori runtime inattesi e non cambia le sue eccezioni/codici diagnostici validati.

## Tassonomia reader-wide M3.8

Il nuovo namespace `EbookReader.Application.Diagnostics` è format-neutral e indipendente da EPUB, Layout e Terminal.Gui.

### ReaderDiagnosticSeverity

```text
Information
Warning
RecoverableError
FatalDocumentError
InternalError
```

- `Information`: informazione utile, nessuna degradazione.
- `Warning`: anomalia non bloccante.
- `RecoverableError`: problema reale per cui è stata applicata una recovery deterministica.
- `FatalDocumentError`: il documento non può proseguire in modo affidabile; non significa crash di EReader.
- `InternalError`: guasto inatteso del reader, distinto dai difetti del documento.

### ReaderOperationStatus

```text
Success
SuccessWithDiagnostics
DocumentUnreadable
InternalFailure
```

Invarianti implementate:

- `Success` non contiene diagnostics;
- `SuccessWithDiagnostics` richiede almeno una diagnostica e vieta fatal/internal errors;
- `DocumentUnreadable` richiede almeno un `FatalDocumentError` e nessun `InternalError`;
- `InternalFailure` richiede almeno un `InternalError` e vieta `FatalDocumentError`.

`CanContinue` è true soltanto per `Success` e `SuccessWithDiagnostics`.

## ReaderDiagnostic

Ogni diagnostica reader-wide contiene:

- `Code`: codice stabile machine-readable senza whitespace;
- `Severity`;
- `Area` format-neutral;
- `Message` umano;
- `RecoveryAction` dichiarata;
- `Resource` opzionale, come path virtuale o target logico;
- `TechnicalDetails` opzionali separati dal messaggio principale.

Non contiene pagina, riga o viewport.

### Aree

```text
Publication
Navigation
Content
Resource
Persistence
Configuration
Reader
```

### Recovery action

```text
None
Continue
ContinueDegraded
RejectDocument
KeepCurrentLocation
UseFallback
AbortOperation
```

M3.8 definisce il vocabolario; le milestone successive useranno progressivamente le recovery pertinenti.

## Bridge EPUB → diagnostics applicativa

Il mapping vive in `EbookReader.Cli.Diagnostics.EpubReaderDiagnosticBridge` perché il CLI è il composition root autorizzato a conoscere sia `EbookReader.Epub` sia `EbookReader.Application`.

Mapping corrente:

```text
Epub Valid, nessuna diagnostica  -> Success
Epub Valid, con diagnostiche     -> SuccessWithDiagnostics
Epub Invalid                     -> DocumentUnreadable
Epub Unsupported                 -> DocumentUnreadable
```

Le categorie EPUB Container/Protection/Package vengono proiettate nell'area format-neutral `Publication`; Navigation e Content restano nelle omonime aree applicative.

Gli `EpubDiagnosticSeverity.Error` associati a `Invalid` o `Unsupported` diventano `FatalDocumentError` con `RejectDocument`.

## Output CLI M3.8

Una diagnostica irreversibile viene ora etichettata chiaramente, per esempio:

```text
[DOCUMENT-UNREADABLE ER-EPUB-CONTAINER-...] <dettaglio specifico>
[DOCUMENT_UNREADABLE] Impossibile aprire il libro in modo affidabile.
EReader ha rifiutato questo documento; il file EPUB non è stato modificato e lo stato di lettura esistente non viene aggiornato.
```

Gli exit code M1.0 restano compatibili: Invalid e Unsupported continuano a essere distinti a livello CLI.

## Cosa M3.8 non fa

- nessun nuovo catch-all globale;
- nessuna riclassificazione automatica delle eccezioni inattese come EPUB invalido;
- nessun repair ZIP/OPF/XHTML;
- nessuna recovery di risorse/capitoli;
- nessuna verifica HTTP dei link;
- nessuna modifica a `state.json` schema 4 o `config.json` schema 1;
- nessuna modifica a ReadingLocation, layout o annotazioni.

Questi punti sono distribuiti tra M3.9–M3.13.

## ADR

Decisione autoritativa: [`adr/0052-reader-wide-diagnostics-stay-format-neutral.md`](adr/0052-reader-wide-diagnostics-stay-format-neutral.md).

## Milestone successive

- M3.9 — Defensive EPUB Loading & Input Security
- M3.10 — EPUB Recovery & Degraded Reading
- M3.11 — Link Integrity & Navigation Security
- M3.12 — Crash Containment & Diagnostics UX
- M3.13 — Corrupted EPUB Corpus & Reliability Gate


## M3.10 — presentazione degraded

Un `EpubValidationStatus.Valid` con diagnostica EPUB `Error` viene proiettato dal bridge M3.8 in `RecoverableError` e `SuccessWithDiagnostics`. La CLI aggiunge un riepilogo `READABLE_DEGRADED`. Un `Warning` senza recovery error produce `READABLE_WITH_WARNINGS`.

Le diagnostiche navigation recuperabili vengono tenute provvisorie finché il `Book` non è costruito: se il primary content fallisce, non vengono mostrate promesse di continuazione contraddittorie.


## M3.11 — diagnostics di link integrity

Nuovi codici stabili:

```text
ER-EPUB-RECOVERY-LINK-001        link interno/noteref non risolvibile, testo preservato
ER-EPUB-SECURITY-LINK-001        schema esterno non ammesso, link non azionabile
ER-EPUB-RECOVERY-NAVIGATION-003  singolo target TOC non risolvibile
```

I primi e il terzo usano `EpubDiagnosticSeverity.Error` su un risultato `Valid`, quindi il bridge li rende `RecoverableError` + `ContinueDegraded`. Lo schema esterno soppresso usa `Warning` + `Continue`. Nessuno di questi casi produce `DocumentUnreadable` se il reading order primario resta valido.


## M3.12 — Internal failure e dettagli tecnici

M3.12 rende eseguibile la categoria `InternalError` introdotta in M3.8. Il composition root intercetta una failure inattesa contenibile e la proietta in:

```text
ER-READER-INTERNAL-001
InternalError
InternalFailure
AbortOperation
exit code 6
```

Il messaggio primario non accusa il documento e non mostra lo stack trace. Con `--diagnostics`, `ReaderDiagnostic.TechnicalDetails` contiene e mostra `Exception.ToString()` in una sezione `[TECHNICAL_DETAILS ...]`.

Il catch generale resta **fuori** da `EpubPublicationValidator`: un bug non viene trasformato in `Invalid` o `Unsupported`. Le failure process-critical (`OutOfMemoryException`, `StackOverflowException`, `AccessViolationException`) sono escluse dal containment ordinario.

Vedi [`CRASH_CONTAINMENT.md`](CRASH_CONTAINMENT.md) e ADR-0056.


## Recovery dei difetti locali del contenuto

```text
ER-EPUB-RECOVERY-CONTENT-002   id XHTML duplicati: vale la prima occorrenza (Warning)
ER-EPUB-RECOVERY-RESOURCE-003  immagini non utilizzabili sostituite da testo (Error, quindi degraded)
```

Viene prodotta al massimo una diagnostica per tipo e per Content Document, con il numero di occorrenze e il primo valore, abbreviato e senza caratteri di controllo.

## Lettura tollerante (ADR-0058)

Un libro difettoso si apre con diagnostiche `Warning` o `Error`; `FatalDocumentError` resta per i libri da cui non si legge nulla. I codici sono elencati in [`VALIDATION_DIAGNOSTICS.md`](VALIDATION_DIAGNOSTICS.md). Difetti formali ed entry escluse sono raggruppati in una sola diagnostica ciascuno, con al massimo tre esempi.

## Diagnostiche dello stato di lettura

```text
ER-STATE-LOAD-001  contenuto dello stato non valido, ignorato
ER-STATE-LOAD-002  stato non accessibile
ER-STATE-LOAD-003  dopo LOAD-002: la sessione non verrà salvata, per non sovrascrivere dati mai letti
ER-STATE-SAVE-001  salvataggio non riuscito
ER-STATE-SAVE-002  il precedente file illeggibile è stato conservato con un altro nome
```
