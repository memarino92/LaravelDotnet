<?php

require $argv[3];
if (PHP_VERSION !== '8.4.29' || PHP_INT_SIZE !== 8 || PHP_OS_FAMILY !== 'Windows' || sapi_windows_cp_get() !== 65001) throw new RuntimeException('Path fixtures require pinned Windows PHP 8.4.29 in UTF-8 mode.');
$paths = ['', '/', '\\', '//', '\\\\', 'foo', 'foo/', '.', '..', 'a/b/c', 'a///b//', 'C:', 'C:/', 'C:\\', 'C:foo', 'C:foo/bar', '1:foo', 'x:y:z', 'ab:c:d', 'path/a:b', 'C:::', 'é:foo', '中:foo', 'é:/', 'é:', 'Ω:foo', '😀:foo', '\\\\server\\share\\file', '\\\\?\\C:\\foo\\bar', '\\\\?\\C:\\foo', '\\\\?\\UNC\\server\\share\\file', "a\0b/c", "a\xffb/c", "é\xff/foo", 'é/😀.php', 'a.php', 'file:stream', '/path/a:b/'];
$rows = [];
function pathRow($operation, $path, $suffix = '', $levels = 1) {
    $GLOBALS['rows'][] = ['operation' => $operation, 'raw' => base64_encode($path), 'suffix' => base64_encode($suffix), 'levels' => (string) $levels, 'error' => null];
}
foreach ($paths as $path) {
    foreach (['', 'foo', 'bar', '.php', 'PHP', '/', '\\', ':', "\xff", "\xa9", 'é', 'o', 'z'] as $suffix) pathRow('basename', $path, $suffix);
    pathRow('classBasename', $path);
    foreach ([-1, 0, 1, 2, 3, 10, PHP_INT_MAX] as $levels) pathRow('dirname', $path, '', $levels);
}
for ($byte = 0; $byte < 256; $byte++) {
    foreach ([chr($byte).'x/tail', 'a/'.chr($byte).'x', chr($byte).':file', 'a/'.chr($byte).':file'] as $path) {
        pathRow('basename', $path); pathRow('classBasename', $path);
        pathRow('dirname', $path); pathRow('dirname', $path, '', 2);
    }
    pathRow('basename', "é", chr($byte));
}
$inputs = $argv[1].'/paths-input.json';
file_put_contents($inputs, json_encode($rows, JSON_THROW_ON_ERROR));
function extractPathFunction($source, $signature) {
    if (!preg_match('/^'.preg_quote($signature, '/').'.*?^\}/ms', $source, $match)) throw new RuntimeException('Missing pinned path function.');
    return $match[0];
}
$basename = extractPathFunction(file_get_contents($argv[1].'/string.c'), 'PHPAPI zend_string *php_basename(');
$dirname = extractPathFunction(file_get_contents($argv[1].'/zend_compile.c'), 'ZEND_API size_t zend_dirname(');
$header = <<<'C'
typedef unsigned long size_t;
typedef int bool;
#define NULL 0
#define PHPAPI
#define ZEND_API
#define CG(name) 1
#define IS_SLASH_P_EX(ptr, first) (*(ptr) == '/')
#define DEFAULT_SLASH '/'
#define php_mblen(s, len) 1
#define php_mb_reset() ((void)0)
typedef struct { unsigned length; char data[65536]; } zend_string;
static zend_string result;
static char input[65536], suffix[65536];
int memcmp(const void *a, const void *b, size_t n) { const unsigned char *x=a, *y=b; for(size_t i=0;i<n;i++) if(x[i]!=y[i])return x[i]-y[i]; return 0; }
zend_string *zend_string_init(const char *p, size_t n, int persistent) { result.length=n; for(size_t i=0;i<n;i++) result.data[i]=p[i]; return &result; }
#define ZSTR_EMPTY_ALLOC() zend_string_init("", 0, 0)
C;
$footer = <<<'C'
unsigned input_ptr(void) { return (unsigned)input; }
unsigned suffix_ptr(void) { return (unsigned)suffix; }
unsigned output_ptr(void) { return (unsigned)result.data; }
unsigned basename_length(unsigned n, unsigned s) { return php_basename(input,n,suffix,s)->length; }
unsigned dirname_length(unsigned n) { return zend_dirname(input,n); }
C;
$source = $argv[1].'/paths-reference.c'; $wasm = $argv[1].'/paths-reference.wasm';
file_put_contents($source, $header."\n".$basename."\n".$dirname."\n".$footer);
function runPathTool($arguments) {
    $process = proc_open($arguments, [1 => ['pipe', 'w'], 2 => ['pipe', 'w']], $pipes);
    if (!is_resource($process)) throw new RuntimeException('Could not start path reference tool.');
    $output = stream_get_contents($pipes[1]); $error = stream_get_contents($pipes[2]); fclose($pipes[1]); fclose($pipes[2]);
    if (proc_close($process) !== 0) throw new RuntimeException($output.$error);
}
runPathTool(['clang', '--target=wasm32', '-O2', '-fno-builtin', '-nostdlib', '-Wl,--no-entry', '-Wl,--initial-memory=1048576', '-Wl,--export=input_ptr', '-Wl,--export=suffix_ptr', '-Wl,--export=output_ptr', '-Wl,--export=basename_length', '-Wl,--export=dirname_length', $source, '-o', $wasm]);
$unix = $argv[1].'/paths-unix.json';
runPathTool(['node', __DIR__.'/reference-string-paths.mjs', $wasm, $inputs, $unix]);
$unixRows = json_decode(file_get_contents($unix), true, flags: JSON_THROW_ON_ERROR);
foreach ($unixRows as &$row) $row['style'] = 'Unix';
unset($row);
foreach ($rows as &$row) {
    $row['style'] = 'Windows'; $path = base64_decode($row['raw']); $suffix = base64_decode($row['suffix']);
    try {
        $value = new Illuminate\Support\Stringable($path);
        $row['result'] = base64_encode(match ($row['operation']) { 'basename' => (string) $value->basename($suffix), 'classBasename' => (string) $value->classBasename(), 'dirname' => (string) $value->dirname((int) $row['levels']) });
    } catch (ValueError $error) { $row['error'] = get_class($error); }
}
unset($row);
$callbacks = [];
foreach (['', 'Class', 'Class@method', 'Class@', '@method', '@', 'a@b@c', "Class@anonymous\0file.php:12\$1", "Class@anonymous\0file@method", "foo@bar@anonymous\0x", "\xff@\xfe"] as $callback)
    foreach ([null, '', 'fallback', "\xff"] as $default) {
        [$target, $method] = (new Illuminate\Support\Stringable($callback))->parseCallback($default);
        $callbacks[] = ['operation' => 'parseCallback', 'style' => 'Native', 'raw' => base64_encode($callback), 'default' => $default === null ? null : base64_encode($default), 'result' => [base64_encode($target), $method === null ? null : base64_encode($method)], 'error' => null];
    }
file_put_contents($argv[2], "[\n  ".implode(",\n  ", array_map(static fn($row) => json_encode($row, JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR), [...$rows, ...$unixRows, ...$callbacks]))."\n]\n");
