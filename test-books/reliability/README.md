# M3.13 reliability corpus

These fixtures are intentionally malformed, degraded or security-sensitive. They are test data, not sample books.
Only a publication from which nothing readable can be extracted is rejected; every other defect becomes a diagnostic.

| Fixture | Expected validator outcome | Required diagnostic | Purpose |
|---|---|---|---|
| valid-minimal.epub | Valid | none | readable control |
| missing-navigation.epub | Valid | ER-EPUB-RECOVERY-NAVIGATION-001 | degraded without TOC |
| missing-image.epub | Valid | ER-EPUB-RECOVERY-RESOURCE-001 | missing referenced image |
| broken-internal-link.epub | Valid | ER-EPUB-RECOVERY-LINK-001 | broken anchor |
| unsafe-external-link.epub | Valid | ER-EPUB-SECURITY-LINK-001 | unsafe scheme suppression |
| missing-container.epub | Valid | ER-EPUB-RECOVERY-STRUCTURE-001 | missing container.xml |
| malformed-container.epub | Valid | ER-EPUB-RECOVERY-STRUCTURE-001 | malformed container.xml |
| missing-opf.epub | Valid | ER-EPUB-RECOVERY-STRUCTURE-002 | declared rootfile absent |
| malformed-opf.epub | Valid | ER-EPUB-RECOVERY-STRUCTURE-002 | malformed OPF XML |
| missing-primary-chapter.epub | Invalid | ER-EPUB-CONTENT-003 | the only chapter is absent |
| malformed-primary-xhtml.epub | Valid | ER-EPUB-RECOVERY-CONTENT-004 | malformed primary XHTML |
| invalid-utf8-primary.epub | Valid | ER-EPUB-RECOVERY-CONTENT-004 | invalid UTF-8 content |
| unsupported-encryption.epub | Unsupported | ER-EPUB-PROTECTION-UNSUPPORTED-001 | the only chapter is encrypted |
| duplicate-entry.epub | Valid | ER-EPUB-SECURITY-ENTRY-001 | duplicate ZIP/OCF path |
| path-traversal-entry.epub | Valid | ER-EPUB-SECURITY-ENTRY-001 | traversal entry |
| drive-prefixed-entry.epub | Valid | ER-EPUB-SECURITY-ENTRY-001 | drive/schema-like archive path |
| symlink-entry.epub | Valid | ER-EPUB-SECURITY-ENTRY-001 | Unix special/symlink entry |
| compression-ratio-bomb.epub | Valid | ER-EPUB-SECURITY-ENTRY-001 | pathological compression ratio |
| oversized-entry-metadata.epub | Valid | ER-EPUB-SECURITY-ENTRY-001 | declared entry above 256 MiB |
| truncated-zip.epub | Invalid | ER-EPUB-CONTAINER-001 | truncated ZIP directory |
