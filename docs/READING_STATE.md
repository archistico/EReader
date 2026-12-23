# M2.0 — Reading State JSON atomico

## Obiettivo

M2.0 rende persistente la posizione di lettura senza rendere persistente il layout.

La fonte di verità rimane:

```text
ReadingLocation
├── SectionId
├── BlockId?
└── CharacterOffset UTF-16
```

Non vengono salvati pagina, riga, viewport o wrapping.

## File di stato

Percorso predefinito:

```text
Environment.SpecialFolder.LocalApplicationData
└── EReader
    └── state.json
```

Su Windows corrisponde normalmente a `%LOCALAPPDATA%\EReader\state.json`.

Per test/uso portabile il percorso può essere sovrascritto con:

```text
EREADER_STATE_FILE=<percorso assoluto o relativo>
```

## Schema M2.0

Esempio:

```json
{
  "schemaVersion": 4,
  "lastBook": {
    "path": "D:\\Ebook\\libro.epub",
    "bookId": "urn:uuid:...",
    "lastOpenedUtc": "2026-08-07T20:00:00+00:00",
    "location": {
      "sectionId": "section-12",
      "blockId": "paragraph-41",
      "characterOffset": 183
    }
  }
}
```

`blockId` può essere assente quando la posizione è l'inizio logico di una sezione.

## Scrittura atomica

`JsonReadingStateStore.Save`:

1. crea la directory se non esiste;
2. crea un `.tmp` univoco nella stessa directory;
3. serializza il documento;
4. forza il flush su disco;
5. rinomina il temporaneo sopra `state.json`;
6. tenta di eliminare eventuali residui temporanei.

Il file è bounded a 1 MiB in lettura.

## Restore

Quando si apre esplicitamente un EPUB, EReader prova a riutilizzare lo snapshot solo se:

```text
same normalized path
AND same BookId
AND Book.ContainsLocation(savedLocation)
```

Altrimenti apre il libro dall'inizio.

Il comando:

```text
ereader --resume
```

riapre il percorso dell'ultimo libro persistito.

## Quando viene salvato

M2.0 salva dopo una chiusura pulita della TUI, quando `TerminalGuiReaderHost.Run` restituisce la `ReadingLocation` finale.

Un kill del processo o crash prima della chiusura può perdere gli ultimi movimenti della sessione; autosave periodico/event-driven è deliberatamente fuori M2.0.

## Plain mode

```text
ereader --plain libro.epub
```

non legge e non modifica lo stato persistente.

Questo mantiene la proiezione CLI deterministica per script, pipe e validation gate.


## M2.4 — Bookmark logici

In M2.4 lo schema è passato a **2**. Oltre a `lastBook` contieneva `bookmarks`, una libreria multi-book di path + BookId + ReadingLocation. Il loader continua ad accettare lo schema 1, interpretandolo come stato senza bookmark.

Nessun bookmark contiene pagina, riga, viewport o layout. Vedi [`BOOKMARKS.md`](BOOKMARKS.md).


## Cronologia M3.0

Lo schema 3 aggiunge `history`, una lista bounded di massimo 200 libri recenti. Ogni voce contiene path assoluto, BookId, titolo, autore opzionale, ultimo accesso e ReadingLocation. Gli schema 1 e 2 restano leggibili; il loro `lastBook` viene promosso a una voce di cronologia in memoria.


## M3.7 — schema 4 annotations

Schema 4 aggiunge `highlights` e `notes`. Gli schema 1/2/3 restano leggibili e producono collezioni annotazioni vuote. Gli highlight sono `Start` inclusivo / `End` esclusivo in UTF-16 e M3.7 li crea nello stesso blocco; le note sono ancorate a `ReadingLocation`. Nessuna coordinata di layout viene aggiunta allo stato. Vedi `HIGHLIGHTS_NOTES.md` e ADR-0051.


## Stato esistente non leggibile

Se `state.json` è corrotto, oltre il limite o scritto da una versione più recente, `Save` lo rinomina in `state.json.invalid-<data UTC>` prima di scrivere il nuovo stato. Segnalibri, note ed evidenziazioni degli altri libri restano così recuperabili.

Se invece il file non è accessibile (bloccato o senza permessi), la sessione prosegue senza persistenza: il contenuto potrebbe essere integro e non va sovrascritto.
