<?php

// The caller verifies the source hash before this trusted upstream literal is evaluated.
$source = file_get_contents($argv[1].'/MimeTypes.php');
if (!preg_match('/    private const MAP = (\[.*?\n    \]);/s', $source, $match)) throw new RuntimeException('Missing pinned MIME map.');
$map = eval('return '.$match[1].';');
$preferred = array_map(fn ($extensions) => $extensions[0], $map);
ksort($preferred, SORT_STRING);
file_put_contents($argv[2], json_encode($preferred, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
