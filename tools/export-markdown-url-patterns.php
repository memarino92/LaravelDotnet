<?php
require $argv[3];
$reflection = new ReflectionClass(League\CommonMark\Extension\Autolink\UrlAutolinkParser::class);
if (hash_file('sha256', $reflection->getFileName()) !== hash_file('sha256', $argv[1].'/UrlAutolinkParser.php')) throw new RuntimeException('Installed URL parser differs from pin.');
$constants = $reflection->getConstants();
$patterns = [];
foreach (['REGEX', 'PATH_QUERY_FRAGMENT_REGEX', 'LINK_TEXT_REGEX', 'QUERY_CONTINUATION_REGEX'] as $name) $patterns[$name] = $constants[$name];
file_put_contents($argv[2], json_encode($patterns, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
