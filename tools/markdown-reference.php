<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('Markdown fixtures require pinned PHP 8.4.29.');
$manifest = json_decode(file_get_contents(__DIR__.'/upstream.json'), true, flags: JSON_THROW_ON_ERROR);
$strFile = (new \ReflectionClass(\Illuminate\Support\Str::class))->getFileName();
if (hash_file('sha256', $strFile) !== $manifest['fixtures']['stringable']['files']['src/Illuminate/Support/Str.php']) throw new \RuntimeException('Installed Str differs from pin.');
if (\Composer\InstalledVersions::getReference('league/commonmark') !== $manifest['dependencies']['league-commonmark']['commit']) throw new \RuntimeException('Installed CommonMark differs from pin.');
$events = [];
function markdownCase($value, $inline, $options = [], $source = 'matrix') {
    try { $result = $inline ? \Illuminate\Support\Str::inlineMarkdown($value, $options) : \Illuminate\Support\Str::markdown($value, $options); }
    catch (\League\CommonMark\Exception\UnexpectedEncodingException $error) {
        $GLOBALS['events'][] = ['source' => $source, 'raw' => base64_encode($value), 'inline' => $inline, 'options' => $options, 'error' => 'encoding'];
        return null;
    }
    catch (\League\Config\Exception\ValidationException $error) {
        $GLOBALS['events'][] = ['source' => $source, 'raw' => $value === null ? null : base64_encode($value), 'inline' => $inline, 'options' => $options, 'error' => 'options'];
        return null;
    }
    $GLOBALS['events'][] = ['source' => $source, 'raw' => $value === null ? null : base64_encode($value), 'inline' => $inline, 'options' => $options, 'result' => base64_encode($result)];
    return $result;
}
