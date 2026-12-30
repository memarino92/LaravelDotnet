<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/encoding-reference.php';
require __DIR__.'/reference-validation/encoding-modes.php';

$data = withEncodingDeprecations(static function () {
    $stateful = ['UTF-7', 'UTF7-IMAP', 'SJIS-Mobile#SOFTBANK', 'JIS', 'ISO-2022-JP', 'ISO-2022-JP-MS', 'HZ', 'ISO-2022-KR',
        'ISO-2022-JP-2004', 'ISO-2022-JP-MOBILE#KDDI', 'CP50220', 'CP50221', 'CP50222'];
    $data = [];
    foreach (encodingNames() as $name) {
        $singles = str_repeat("\0", 32);
        for ($i = 0; $i < 256; $i++) if (mb_check_encoding(chr($i), $name)) setEncodingBit($singles, $i);
        $pairs = str_repeat("\0", 8192);
        $composable = true;
        for ($a = 0; $a < 256; $a++) {
            $first = chr($a);
            for ($b = 0; $b < 256; $b++) {
                $valid = mb_check_encoding($first.chr($b), $name);
                if ($valid) setEncodingBit($pairs, ($a << 8) | $b);
                if ($valid !== (encodingBit($singles, $a) && encodingBit($singles, $b))) $composable = false;
            }
        }
        $kind = match (true) {
            $name === 'UTF-7' => 'utf7',
            $name === 'UTF7-IMAP' => 'utf7imap',
            $name === 'HZ' => 'hz',
            in_array($name, $stateful, true) => 'stateful',
            str_starts_with($name, 'UTF-8') => 'utf8',
            str_starts_with($name, 'UTF-16') => 'utf16',
            str_starts_with($name, 'UTF-32') => 'utf32',
            str_starts_with($name, 'UCS-2') => 'ucs2',
            str_starts_with($name, 'UCS-4') => 'ucs4',
            str_starts_with($name, 'GB18030') => 'gb18030',
            in_array($name, ['EUC-JP', 'eucJP-win', 'EUC-JP-2004', 'CP51932'], true) => 'eucJp',
            $name === 'EUC-TW' => 'eucTw',
            $composable => 'single',
            default => 'double',
        };
        $row = ['kind' => $kind, 'single' => base64_encode($singles), 'pairs' => $composable ? null : base64_encode($pairs)];
        if ($kind === 'stateful') {
            $row['kind'] = 'modes';
            $row += encodingModeTables($name);
        }
        if ($kind === 'hz') {
            $shiftedSingle = str_repeat("\0", 32);
            $shiftedPairs = str_repeat("\0", 8192);
            for ($a = 0; $a < 256; $a++) {
                if (mb_check_encoding('~{'.chr($a).'~}', $name)) setEncodingBit($shiftedSingle, $a);
                for ($b = 0; $b < 256; $b++)
                    if (mb_check_encoding('~{'.chr($a).chr($b).'~}', $name)) setEncodingBit($shiftedPairs, $a * 256 + $b);
            }
            $row['shiftedSingle'] = base64_encode($shiftedSingle);
            $row['shiftedPairs'] = base64_encode($shiftedPairs);
        }
        if ($kind === 'utf7' || $kind === 'utf7imap') {
            $units = str_repeat("\0", 8192);
            for ($i = 0; $i < 65536; $i++) {
                $encoded = rtrim(base64_encode(pack('n', $i)), '=');
                $encoded = $kind === 'utf7imap' ? '&'.str_replace('/', ',', $encoded).'-' : '+'.$encoded.'-';
                if (mb_check_encoding($encoded, $name)) setEncodingBit($units, $i);
            }
            $row['shiftedUnits'] = base64_encode($units);
        }
        if ($kind === 'eucJp') {
            $triples = str_repeat("\0", 8192);
            for ($i = 0; $i < 65536; $i++) if (mb_check_encoding("\x8f".chr($i >> 8).chr($i & 255), $name)) setEncodingBit($triples, $i);
            $row['triples'] = base64_encode($triples);
        }
        if ($kind === 'eucTw') {
            $quads = str_repeat("\0", (16 * 94 * 94 + 7) >> 3);
            for ($plane = 0; $plane < 16; $plane++)
                for ($a = 0; $a < 94; $a++)
                    for ($b = 0; $b < 94; $b++)
                        if (mb_check_encoding("\x8e".chr(0xa1 + $plane).chr(0xa1 + $a).chr(0xa1 + $b), $name)) setEncodingBit($quads, ($plane * 94 + $a) * 94 + $b);
            $row['quads'] = base64_encode($quads);
        }
        if ($kind === 'gb18030') {
            $ranges = [];
            $start = null;
            $count = 126 * 10 * 126 * 10;
            for ($i = 0; $i <= $count; $i++) {
                $valid = $i < $count && mb_check_encoding(chr(0x81 + intdiv($i, 12600)).chr(0x30 + intdiv($i % 12600, 1260)).chr(0x81 + intdiv($i % 1260, 10)).chr(0x30 + $i % 10), $name);
                if ($valid && $start === null) $start = $i;
                if (!$valid && $start !== null) { $ranges[] = [$start, $i]; $start = null; }
            }
            $row['quadRanges'] = $ranges;
        }
        $data[$name] = $row;
    }
    return $data;
});
file_put_contents($argv[2], json_encode($data, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
