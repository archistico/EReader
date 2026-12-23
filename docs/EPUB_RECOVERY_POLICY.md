# EPUB Recovery Policy

**Stato:** M3.10 Hotfix 2 e M3.11 Hotfix 1 VALIDATED; M3.12/M3.13 CANDIDATE STACKED.  
**Baseline autoritativa:** M3.11 Hotfix 1 VALIDATED.  
**Baseline validata:** `M3.13 HOTFIX 1 VALIDATION PASSED`.  
**Gate candidate UI corrente:** `M3.13 HOTFIX 4 VALIDATION PASSED`.

## Principio

Solo i casi estremi rifiutano un libro ([ADR-0058](adr/0058-only-unreadable-publications-are-rejected.md)). In ogni altro caso EReader mostra tutto il contenuto recuperabile e dichiara che cosa ha ignorato, sostituito o stimato. La recovery resta deterministica: lo stesso file produce sempre lo stesso libro.

> **Un EPUB può essere illeggibile. EReader no.**

Gli esiti concettuali sono:

```text
CONTINUE
CONTINUE_WITH_WARNING
CONTINUE_DEGRADED
REJECT_DOCUMENT
INTERNAL_ERROR
```

La facade EPUB continua a esporre `Valid`, `Invalid`, `Unsupported`. Un `Valid` può contenere diagnostiche; il bridge M3.8 lo proietta in `SuccessWithDiagnostics` e usa `RecoverableError`/`Warning` per spiegare il degraded reading.

## Matrice

| Condizione | Esito | Recovery |
|---|---|---|
| Metadata EPUB opzionali assenti | `CONTINUE` | nessuna diagnostica: l'assenza è valida |
| Cover/CSS/altra risorsa locale non essenziale dichiarata ma assente | `CONTINUE_WITH_WARNING` | risorsa ignorata, nessuna ricerca esterna |
| TOC/Nav EPUB3 assente | `CONTINUE_DEGRADED` | `TableOfContents.Empty` + diagnostica |
| TOC/Nav EPUB3 o NCX difettoso | `CONTINUE_WITH_WARNING` | restano le voci utilizzabili; se il nav non ne ha, si prova l'NCX |
| Nessun indice utilizzabile | `CONTINUE_DEGRADED` | `TableOfContents.Empty` + diagnostica |
| Target TOC non risolvibile nel `Book` leggibile | `CONTINUE_DEGRADED` | M3.11 Hotfix 1: foglia rotta omessa; parent con figli validi mantenuto come grouping non navigabile; resto del TOC preservato |
| Immagine locale dichiarata e referenziata ma assente | `CONTINUE_DEGRADED` | `ImageBlock`/alt text preservati, preview non disponibile |
| Risorsa remota `http/https` | `CONTINUE` | descrittore possibile, nessun fetch automatico |
| Spine item `linear="no"` con `EpubContentException` attesa | `CONTINUE_DEGRADED` | sezione supplementare saltata, diagnostica |
| Capitolo primary mancante, illeggibile, cifrato o non supportato | `CONTINUE_DEGRADED` | sezione con l'avviso `[Capitolo non disponibile]` |
| Capitolo con codifica errata, caratteri vietati, file danneggiato o oltre i limiti di struttura | `CONTINUE_DEGRADED` | testo decodificato per approssimazione, o testo semplice senza struttura |
| Media type del capitolo errato, immagine usata come pagina | `CONTINUE` | mostrati comunque |
| `mimetype` errato, `container.xml` inutilizzabile o con percorso errato | `CONTINUE_WITH_WARNING` | si usa l'OPF presente nell'archivio |
| OPF con metadata mancanti, item o itemref non validi | `CONTINUE_WITH_WARNING` | si usano le dichiarazioni valide |
| OPF assente, illeggibile o senza capitoli utilizzabili | `CONTINUE_DEGRADED` | capitoli presenti nell'archivio in ordine di nome file, dichiarato come stimato |
| Entry ZIP non sicura, duplicata o oltre i budget M3.9 | `CONTINUE_WITH_WARNING` | entry esclusa dall'indice e mai aperta |
| `encryption.xml` malformato | `CONTINUE_WITH_WARNING` | valgono solo le dichiarazioni leggibili |
| Risorse cifrate accanto a capitoli in chiaro | `CONTINUE_DEGRADED` | mai decrittate; avviso o testo sostitutivo |
| File che non è uno ZIP leggibile, o con oltre 100.000 entry | `REJECT_DOCUMENT` | nessuna |
| Nessun documento XHTML/HTML nell'archivio | `REJECT_DOCUMENT` | nessuna |
| Nessun capitolo primary leggibile | `REJECT_DOCUMENT` (`Unsupported` se ci sono risorse cifrate) | nessuna circumvention |
| Eccezione inattesa EReader | non convertita da M3.10 | containment previsto in M3.12 |

## Navigation degradabile, non sintetica

M3.10 considera la navigation un aid separato dal reading order. Se navigation XHTML/NCX non è disponibile o non può essere interpretata, il reader può continuare **solo dopo** che il contenuto principale ha prodotto un `Book` valido.

La recovery non genera automaticamente un indice dallo spine. `TableOfContents.Empty` è preferito a un TOC inventato.

Anche una entry di navigation danneggiata o esclusa per sicurezza equivale a navigation assente: non impedisce la lettura del contenuto.

## Spine primary e supplementare

La distinzione è quella OPF già presente nel modello:

- `linear="yes"` o attributo `linear` assente → **primary**;
- `linear="no"` → **supplementary**.

Un item supplementare illeggibile viene saltato; un item primary illeggibile lascia un avviso al suo posto. Vengono gestite solo `EpubContentException` ed `EpubContainerException`, mai eccezioni runtime arbitrarie.

Gli `SectionId` continuano a usare l'indice originale dello spine (`spine-000001-...`, `spine-000002-...`): saltare una sezione non rinumera le successive.

### Commit transazionale degli anchor

Ogni Content Document viene parsato contro un dizionario locale di anchor. Gli anchor sono aggiunti alla vista globale solo quando l'intera sezione è stata parsata con successo. Una sezione supplementare scartata non può quindi lasciare target parziali.

## Risorse mancanti

`EpubPackageReader.Read(...)` pubblico conserva il contratto strict: una risorsa locale manifest mancante produce `ManifestResourceNotFound`.

La facade `EpubPublicationValidator` usa invece una lettura OPF recovery-aware che differisce il controllo di esistenza delle risorse locali. Questo permette di classificare il ruolo della risorsa prima di decidere l'esito:

- risorsa di navigation → policy navigation;
- risorsa di spine → policy primary/supplementary;
- immagine effettivamente referenziata dal `Book` → `RecoverableError`;
- altra risorsa locale non essenziale → `Warning`.

Nessuna risorsa mancante autorizza EReader a cercare file omonimi sul filesystem, ad attraversare directory o ad accedere alla rete.

## Immagini

Il Domain conserva l'`ImageBlock`, il `ResourceId`, l'alt text e la caption anche quando il file immagine dichiarato nel manifest è assente. Il rendering testuale resta quindi deterministico e può mostrare il placeholder già previsto da M3.4.

M3.10 diagnostica l'assenza fisica della risorsa. La validazione del contenuto binario specifico del formato immagine non viene trasformata in un decoder grafico interno: l'anteprima esterna resta bounded e fallisce localmente se il viewer non può aprire la risorsa.

## Link: transazione logica

M3.11 completa la transazione logica dei link:

1. identificare il link;
2. validare il target;
3. solo dopo il successo aggiungere l'origine al back-stack;
4. solo dopo il successo cambiare `ReadingLocation`.

Se il target fallisce, origine e stack devono restare invariati.

## Apertura libro: commit tardivo

Le diagnostiche di recovery navigation vengono mantenute provvisorie finché il contenuto non ha prodotto un `Book` leggibile. Se nessun capitolo primary è leggibile, non viene mostrato un messaggio contraddittorio del tipo "la lettura continua senza TOC": resta soltanto la diagnostica irreversibile.

La persistenza TUI continua ad avvenire soltanto dopo una sessione avviata su un `Book` valido. Un documento `Invalid`/`Unsupported` non entra nel percorso `ReadValidBook(...)` e non aggiorna lo stato di lettura.

## Persistenza

Recovery e diagnostica sono indipendenti dalla geometria del terminale. M3.10 non cambia:

- `ReadingLocation`;
- state schema 4;
- config schema 1;
- bookmark;
- highlight;
- note personali.

Le annotazioni M3.7 restano validate contro `BookId` e `ReadingLocation`.

## Fuori scope M3.10

Restano esplicitamente alle milestone successive:

- recovery granulare dei singoli hyperlink/anchor rotti — inclusa nella candidate M3.11;
- crash containment di eccezioni interne inattese — M3.12;
- corpus sistematico di EPUB corrotti con expected outcome — M3.13;
- tuning performance su libri eccezionalmente grandi — M5.0.


### Recovery hyperlink M3.11

Nel percorso recovery-aware sono recuperabili a granularità di singolo link: fragment inesistente, target fuori dal reading order navigabile e riferimenti locali non validi/traversal. Il testo inline resta nel `Book`, ma non viene creato un target azionabile. Gli schemi esterni non ammessi sono soppressi con Warning; non vengono reinterpretati come link locali.

La recovery non esegue guessing: non cerca anchor simili, file omonimi, backlink alternativi o URL remoti.


## M3.12 — Internal failure non è una recovery EPUB

Una `InternalFailure` non entra nella matrice di repair/degraded reading. Il composition root interrompe l'operazione, preserva come riferimento lo stato persistente già valido e segnala `ER-READER-INTERNAL-001`. Nessuna exception inattesa autorizza skip di capitoli, sintesi di TOC, ricerca fuori package o riclassificazione `Invalid`.


## Difetti locali nel contenuto primary

| Condizione | Esito | Recovery |
|---|---|---|
| `id` duplicato nello stesso Content Document | `CONTINUE_WITH_WARNING` | vale la prima occorrenza |
| `img` di blocco fuori dal manifest, remota, `data:` o non immagine | `CONTINUE_DEGRADED` | testo `[Immagine non disponibile: alt — caption]`, nessun fetch |

Vale solo per il percorso recovery-aware della facade; il parser pubblico strict mantiene i relativi errori.
