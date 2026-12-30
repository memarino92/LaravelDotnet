<?php

namespace LaravelDotnetReference;

/** Record mode languages and refine transition observations until equivalent modes agree. */
function encodingModeTables(string $name): array
{
    $resets = in_array($name, ['SJIS-Mobile#SOFTBANK', 'ISO-2022-KR'], true) ? ["\x0f"] : ["\x1b(B", "\x0f"];
    $profile = static function (string $prefix) use ($name, $resets): ?array {
        $exit = null;
        foreach ($resets as $candidate) if (mb_check_encoding($prefix.$candidate, $name)) { $exit = $candidate; break; }
        if ($exit === null) return null;
        $single = str_repeat("\0", 32);
        $pairs = str_repeat("\0", 8192);
        for ($a = 0; $a < 256; $a++) {
            $start = $prefix.chr($a);
            if (mb_check_encoding($start.$exit, $name)) setEncodingBit($single, $a);
            for ($b = 0; $b < 256; $b++) if (mb_check_encoding($start.chr($b).$exit, $name)) setEncodingBit($pairs, $a * 256 + $b);
        }
        return ['prefix' => $prefix, 'exit' => $exit, 'end' => mb_check_encoding($prefix, $name), 'single' => $single, 'pairs' => $pairs];
    };
    $modes = [$profile('') ?? throw new \RuntimeException('Missing initial encoding mode.')];
    foreach (["\x0e", "\x0f"] as $control) if (($row = $profile($control)) !== null) $modes[] = $row;
    $commands = ["\x0e", "\x0f"];
    $candidates = [];
    $intermediates = [''];
    for ($a = 0x20; $a <= 0x2f; $a++) {
        $intermediates[] = chr($a);
        for ($b = 0x20; $b <= 0x2f; $b++) $intermediates[] = chr($a).chr($b);
    }
    foreach ($intermediates as $intermediate)
        for ($final = 0x30; $final <= 0x7e; $final++) $candidates[] = "\x1b".$intermediate.chr($final);
    $scanned = [];
    $extraProbes = [];
    for ($round = 0; $round < 128; $round++) {
        // Enumerate complete ISO-2022 escape words in every discovered mode, including carrier extensions.
        for ($index = 0; $index < count($modes); $index++) {
            $prefix = $modes[$index]['prefix'];
            if (isset($scanned[$prefix])) continue;
            $scanned[$prefix] = true;
            foreach ($candidates as $command) {
                if (in_array($command, $commands, true)) continue;
                foreach ($resets as $exit) {
                    if (!mb_check_encoding($prefix.$command.$exit, $name)) continue;
                    $commands[] = $command;
                    $modes[] = $profile($prefix.$command) ?? throw new \RuntimeException('Unframeable encoding mode.');
                    break;
                }
            }
            if (count($modes) > 64) throw new \RuntimeException('Unexpected encoding mode count for '.$name);
        }
        sort($commands, SORT_STRING);
        $probes = array_merge([''], $resets, $extraProbes);
        foreach ($commands as $command) {
            $probes[] = $command;
            foreach ($resets as $exit) $probes[] = $command.$exit;
        }
        // A different character language must have a distinguishing one/two-byte unit.
        for ($a = 0; $a < count($modes); $a++) for ($b = 0; $b < $a; $b++) {
            foreach (['single' => 256, 'pairs' => 65536] as $field => $count) {
                if ($modes[$a][$field] === $modes[$b][$field]) continue;
                for ($unit = 0; $unit < $count; $unit++) {
                    if (encodingBit($modes[$a][$field], $unit) === encodingBit($modes[$b][$field], $unit)) continue;
                    $bytes = $field === 'single' ? chr($unit) : chr($unit >> 8).chr($unit & 255);
                    $probes[] = $bytes;
                    foreach ($resets as $exit) $probes[] = $bytes.$exit;
                    break;
                }
            }
        }
        $probes = array_values(array_unique($probes, SORT_STRING));
        $signature = static function (string $prefix) use ($name, $probes): string {
            $result = '';
            foreach ($probes as $probe) $result .= mb_check_encoding($prefix.$probe, $name) ? '1' : '0';
            return $result;
        };
        $signatures = array_map(static fn ($mode) => $signature($mode['prefix']), $modes);
        $classes = [];
        foreach ($signatures as $index => $key) $classes[$key] ??= $index;
        $invalid = str_repeat('0', count($probes));
        $transitions = [];
        $restart = false;
        foreach ($modes as $index => $mode) {
            $targets = [];
            foreach ($commands as $command) {
                $key = $signature($mode['prefix'].$command);
                if ($key === $invalid) { $targets[] = -1; continue; }
                if (!isset($classes[$key])) {
                    $modes[] = $profile($mode['prefix'].$command) ?? throw new \RuntimeException('Undiscovered partial encoding state.');
                    $restart = true;
                    break 2;
                }
                $targets[] = $classes[$key];
            }
            $transitions[$index] = $targets;
        }
        if ($restart) continue;
        foreach ($modes as $index => $mode) {
            $representative = $classes[$signatures[$index]];
            if ($transitions[$index] === $transitions[$representative]) continue;
            foreach ($commands as $commandIndex => $command) {
                if ($transitions[$index][$commandIndex] === $transitions[$representative][$commandIndex]) continue;
                foreach ($probes as $probe) {
                    $suffix = $command.$probe;
                    if (mb_check_encoding($mode['prefix'].$suffix, $name) === mb_check_encoding($modes[$representative]['prefix'].$suffix, $name)) continue;
                    $extraProbes[] = $suffix;
                    $restart = true;
                    break 3;
                }
                throw new \RuntimeException('Missing transition discriminator.');
            }
        }
        if ($restart) continue;
        return ['commands' => array_map(base64_encode(...), $commands), 'modes' => array_map(static function ($mode, $index) use ($transitions) {
            return ['prefix' => base64_encode($mode['prefix']), 'exit' => base64_encode($mode['exit']), 'end' => $mode['end'],
                'single' => base64_encode($mode['single']), 'pairs' => base64_encode($mode['pairs']), 'transitions' => $transitions[$index]];
        }, $modes, array_keys($modes))];
    }
    throw new \RuntimeException('Encoding transition refinement did not converge for '.$name);
}
