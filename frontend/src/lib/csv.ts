/** RFC 4180 CSV, read and written in the browser. Reading accepts a UTF-8 byte order mark, CRLF or
 *  LF line ends, quoted fields with commas, quotes, or line breaks, and either `,` or `;` as the
 *  delimiter (spreadsheets in Spanish and Portuguese save with `;`), detected from the first line.
**/

const bom = "﻿";

// Rows of fields, or null when a quoted field never closes. Empty lines are skipped.
export function parseCsv(text: string): string[][] | null {
  const source = text.startsWith(bom) ? text.slice(1) : text;
  const delimiter = detectDelimiter(source);
  const rows: string[][] = [];
  let row: string[] = [];
  let field = "";
  let quoted = false;
  let at = 0;

  const endRow = () => {
    row.push(field);
    if (row.length > 1 || row[0] !== "") rows.push(row);
    row = [];
    field = "";
  };

  while (at < source.length) {
    const char = source[at];
    if (quoted) {
      if (char === '"' && source[at + 1] === '"') {
        field += '"';
        at += 2;
        continue;
      }
      if (char === '"') quoted = false;
      else field += char;
      at++;
      continue;
    }
    if (char === '"' && field === "") quoted = true;
    else if (char === delimiter) {
      row.push(field);
      field = "";
    } else if (char === "\r" && source[at + 1] === "\n") {
      endRow();
      at++;
    } else if (char === "\n" || char === "\r") endRow();
    else field += char;
    at++;
  }
  if (quoted) return null;
  endRow();
  return rows;
}

// The file's text: a byte order mark (so spreadsheets read it as UTF-8), comma-separated, CRLF line ends.
export function toCsv(rows: string[][]): string {
  return bom + rows.map((row) => row.map(quote).join(",")).join("\r\n") + "\r\n";
}

const quote = (field: string) => (/[",;\r\n]/.test(field) ? `"${field.replaceAll('"', '""')}"` : field);

// The delimiter of the first line, outside quotes: `;` when it appears more often than `,`.
function detectDelimiter(source: string): string {
  let commas = 0;
  let semicolons = 0;
  let quoted = false;
  for (const char of source) {
    if (char === '"') quoted = !quoted;
    else if (!quoted && (char === "\n" || char === "\r")) break;
    else if (!quoted && char === ",") commas++;
    else if (!quoted && char === ";") semicolons++;
  }
  return semicolons > commas ? ";" : ",";
}
