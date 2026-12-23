# ADR-0058 — Si rifiuta soltanto una pubblicazione da cui non si può leggere nulla

- **Stato:** Accepted
- **Data:** 2026-12-23
- **Supera in parte:** ADR-0053 (rifiuto dell'intero libro per una entry non sicura), ADR-0054 (primary spine failure e package difettoso fatali)

## Contesto

Molti EPUB in circolazione violano la specifica senza essere illeggibili: `mimetype` con un a capo, metadata mancanti, un capitolo assente, un indice malformato, font offuscati con media type storici. La pipeline li rifiutava per intero.

## Decisione

Solo i casi estremi rifiutano un libro. In ogni altro caso EReader mostra tutto il contenuto recuperabile e segnala che cosa ha ignorato, sostituito o stimato.

- I parser pubblici (`EpubContainer.Open`, `EpubPackageReader.Read`, `EpubNavigationReader.Read`, `EpubBookReader.Read`, `EpubProtectionInspector`) restano strict. La tolleranza vive solo nel percorso operativo di `EpubPublicationValidator` e nella lettura delle immagini di un libro già aperto.
- Il percorso strict viene tentato per primo: un EPUB conforme produce lo stesso risultato di prima.
- Una entry ZIP non sicura (traversal, prefisso drive, symlink, dimensione o compressione patologica, duplicato) è esclusa dall'indice e quindi irraggiungibile. Non viene mai aperta e non impedisce di leggere il resto.
- Un capitolo primary illeggibile lascia un avviso al suo posto: la perdita non è mai silenziosa.
- Se il package non fornisce un ordine di lettura, l'ordine è stimato dai nomi dei file e la diagnostica lo dichiara.
- Le risorse cifrate non vengono decrittate né interpretate come testo.

Il libro è rifiutato quando il file non è uno ZIP leggibile o supera 100.000 entry, quando non contiene alcun documento XHTML/HTML, o quando nessun capitolo primary è leggibile. Se in quest'ultimo caso ci sono risorse cifrate, l'esito è `Unsupported`.

## Conseguenze

- Un libro con difetti si apre con diagnostiche `Warning` o `Error` (`[READABLE_WITH_WARNINGS]`, `[READABLE_DEGRADED]`).
- Un ordine stimato può non essere quello originale.
- I budget di ADR-0053 restano validi per tutto ciò che viene letto.

## Alternative

- **Allentare i parser strict:** scartata, perché confonderebbe il contratto di conformità con la scelta di tolleranza.
- **Saltare in silenzio i capitoli illeggibili:** scartata, perché nasconderebbe una perdita di contenuto.
