-- Superuser remote storage, protocol version 1.

-- One row per record. size: UTF-8 bytes of body. wire: UTF-8 bytes of JSON.stringify([path, body]), what the record
-- takes in a records/pull answer. updated: when the row was last written, in milliseconds since 1970.
-- body is the last column, so reading the columns before it never walks a large body.
CREATE TABLE records (
  path TEXT PRIMARY KEY NOT NULL,
  size INTEGER NOT NULL,
  wire INTEGER NOT NULL,
  updated INTEGER NOT NULL,
  body TEXT NOT NULL
);

-- Pieces of the upload in progress: batch number u, piece number i, piece text d.
CREATE TABLE pieces (
  u INTEGER NOT NULL,
  i INTEGER NOT NULL,
  d TEXT NOT NULL,
  PRIMARY KEY (u, i)
);

-- writer: the id of the server allowed to write, or ''. seq: the last change applied.
-- complete: 0 while a full upload is under way, else 1.
CREATE TABLE meta (
  k TEXT PRIMARY KEY NOT NULL,
  v
);

INSERT INTO meta (k, v) VALUES ('writer', ''), ('seq', 0), ('complete', 1);
