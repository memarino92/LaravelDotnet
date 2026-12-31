<?php
namespace LaravelDotnetReference;
require __DIR__.'/markdown-reference.php';
foreach (json_decode(file_get_contents($argv[1].'/spec.json'), true, flags: JSON_THROW_ON_ERROR) as $example)
    foreach ([false,true] as $inline) markdownCase($example['markdown'], $inline, [], 'CommonMark 0.31.2 example '.$example['example']);
file_put_contents($argv[2], json_encode(['source'=>'CommonMark 0.31.2 by John MacFarlane, CC-BY-SA-4.0; see LICENSE.commonmark-spec.md', 'cases'=>$events], JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
