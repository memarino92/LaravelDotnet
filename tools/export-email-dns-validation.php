<?php

use Egulias\EmailValidator\EmailLexer;
use Egulias\EmailValidator\Validation\DNSCheckValidation;
use Egulias\EmailValidator\Validation\DNSGetRecordWrapper;
use Egulias\EmailValidator\Validation\DNSRecords;

require $argv[3] ?? __DIR__.'/reference-validation/vendor/autoload.php';
if (!extension_loaded('intl')) throw new RuntimeException('Email DNS fixtures require PHP intl.');
if (hash_file('sha256', (new ReflectionClass(DNSCheckValidation::class))->getFileName()) !== hash_file('sha256', $argv[1].'/DNSCheckValidation.php')) {
    throw new RuntimeException('Installed DNS validation differs from the pinned source.');
}
$source = file_get_contents($argv[1].'/DNSCheckValidationTest.php');
$providers = '';
foreach (['validEmailsProvider', 'localOrReservedEmailsProvider'] as $method) {
    if (!preg_match('/    public static function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected|\/\*))/s', $source, $match)) throw new RuntimeException('Missing provider '.$method);
    $providers .= $match[0];
}
eval('class PinnedEmailDnsProviders {'.$providers.'}');
$mx = ['type' => 'MX', 'target' => 'mail.example.net'];
$a = ['type' => 'A'];
$aaaa = ['type' => 'AAAA'];
$empty = ['records' => []];
$scenarios = [];
foreach (PinnedEmailDnsProviders::validEmailsProvider() as [$email]) $scenarios[] = ['source' => 'validEmailsProvider', 'email' => $email, 'primary' => ['records' => [$mx]], 'ipv6' => $empty, 'expected' => true];
foreach (PinnedEmailDnsProviders::localOrReservedEmailsProvider() as [$host]) {
    foreach ([$host, 'user@host.'.$host] as $email) $scenarios[] = ['source' => 'localOrReservedEmailsProvider', 'email' => $email, 'primary' => ['records' => [$mx]], 'ipv6' => $empty, 'expected' => false];
}
$responses = [
    'mx' => ['records' => [$mx]], 'a' => ['records' => [$a]], 'none' => $empty,
    'error' => ['records' => [], 'error' => true], 'null-mx' => ['records' => [['type' => 'MX', 'target' => '.']]],
    'missing-target' => ['records' => [['type' => 'MX']]], 'mixed-mx' => ['records' => [['type' => 'MX', 'target' => ''], $mx]],
    'a-null-mx' => ['records' => [$a, ['type' => 'MX', 'target' => '.']]], 'missing-type' => ['records' => [[]]],
];
foreach (['user@example.net', 'user@sub.example.net', 'user@ñandu.cl', 'user@example.NET', 'user@example.net.', 'not an email@example.net'] as $email) {
    foreach ($responses as $name => $primary) {
        foreach (['none' => $empty, 'aaaa' => ['records' => [$aaaa]], 'error' => ['records' => [], 'error' => true]] as $ipv6Name => $ipv6) {
            $scenarios[] = ['source' => $name.'-'.$ipv6Name, 'email' => $email, 'primary' => $primary, 'ipv6' => $ipv6];
        }
    }
}
$scenarios[] = ['source' => 'parent-fails-child-succeeds', 'email' => 'x@sub.example.net', 'primary' => $empty, 'ipv6' => $empty,
    'overrides' => ['sub.example.net' => ['primary' => ['records' => [$mx]], 'ipv6' => $empty]]];
$rows = [];
foreach ($scenarios as $scenario) {
    $wrapper = new class($scenario) extends DNSGetRecordWrapper {
        public array $queries = [];
        public function __construct(private array $scenario) {}
        public function getRecords(string $host, int $type): DNSRecords {
            $query = $type === DNS_AAAA ? 'ipv6' : 'primary';
            $this->queries[] = [$host, $query];
            $response = $this->scenario['overrides'][$host][$query] ?? $this->scenario[$query];
            return new DNSRecords($response['records'], $response['error'] ?? false);
        }
    };
    $valid = (new DNSCheckValidation($wrapper))->isValid($scenario['email'], new EmailLexer());
    if (isset($scenario['expected']) && $scenario['expected'] !== $valid) throw new RuntimeException('Pinned provider assertion failed.');
    unset($scenario['expected']);
    $rows[] = $scenario + ['valid' => $valid, 'queries' => $wrapper->queries];
}
file_put_contents($argv[2], json_encode(['cases' => $rows], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n");
