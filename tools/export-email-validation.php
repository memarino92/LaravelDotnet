<?php

namespace LaravelDotnetReference;

use RuntimeException;

require __DIR__.'/reference-validation/replay.php';
$methods = [
    'testValidateEmail', 'testValidateEmailWithInternationalCharacters', 'testValidateEmailWithStrictCheck',
    'testValidateEmailWithFilterCheck', 'testValidateEmailWithFilterUnicodeCheck', 'testValidateEmailWithCustomClassCheck',
];
$source = file_get_contents($argv[1].'/ValidationValidatorTest.php');
$declarations = '';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.preg_quote($method, '/').'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s', $source, $match)) {
        throw new RuntimeException("Missing pinned method $method.");
    }
    $declarations .= $match[0]."\n";
}
eval('namespace LaravelDotnetReference; use Egulias\EmailValidator\Validation\NoRFCWarningsValidation; use Illuminate\Container\Container; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayEmailCases extends Cases {'.$declarations.'}');
$cases = new ReplayEmailCases;
foreach ($methods as $method) {
    $cases->method = $method;
    $cases->$method();
    \Illuminate\Validation\Validator::flushState();
}
$cases->method = 'emailSyntaxMatrix';
$translator = $cases->getIlluminateArrayTranslator();
$values = [
    null, false, true, 123, [], ['foo@example.com'], '', ' ', 'aslsdlks',
    'foo@example.com', 'foo@bar', 'foo@localhost', 'foo@bar ', ' foo@bar.com', 'foo@bar.com ',
    'foo@gmäil.com', 'exämple@example.com', 'exämple@exämple.com', 'δοκιμή@παράδειγμα.δοκιμή',
    '😀@example.com', 'foo@😀.com', 'foo+tag@example.com', 'foo..bar@example.com',
    '.foo@example.com', 'foo.@example.com', 'foo@.example.com', 'foo@example.com.',
    'foo@example..com', 'foo@-example.com', 'foo@example-.com', 'foo@foo_bar.com', 'foo@123.456',
    'foo@[127.0.0.1]', 'foo@[127.1]', 'foo@[IPv6:2001:db8::1]', 'foo@[IPv6:::1]', 'foo@[abc]',
    '"foo bar"@example.com', '"foo"@example.com', '""@example.com', '"foo\\bar"@example.com',
    'foo(comment)@example.com', '(comment)foo@example.com', 'foo@(comment)example.com', 'foo@example.com(comment)',
    'foo @example.com', 'foo@ example.com', 'foo.bar@example.com', 'foo."bar"@example.com',
    'Foo <foo@example.com>', '<foo@example.com>', 'foo@example.com,bar@example.com',
    "foo\r\n@example.com", "\"foo\r\nBcc: victim@example.com\"@example.com", "foo\t@example.com",
    "\"foo\tbar\"@example.com", "foo\0@example.com", "\"foo\0bar\"@example.com",
    str_repeat('a', 64).'@example.com', str_repeat('a', 65).'@example.com',
    str_repeat('é', 32).'@example.com', str_repeat('é', 33).'@example.com',
    'foo@'.str_repeat('a', 63).'.com', 'foo@'.str_repeat('a', 64).'.com',
    str_repeat('a', 64).'@'.str_repeat('b', 63).'.'.str_repeat('c', 63).'.'.str_repeat('d', 59),
    str_repeat('a', 64).'@'.str_repeat('b', 63).'.'.str_repeat('c', 63).'.'.str_repeat('d', 60),
];
foreach ($values as $value) {
    foreach (['email', 'email:strict', 'email:filter', 'email:filter_unicode', 'email:rfc,filter', 'email:unknown'] as $rule) {
        new RecordingValidator($translator, ['x' => $value], ['x' => $rule]);
        $cases->captureCurrent();
    }
}
$cases->method = 'emailSyntaxEdgeMatrix';
$locals = [
    'a', 'a.b', 'a..b', 'foo\\bar', 'foo\\+bar', '"a"b', 'a"b"', '"a".b', '"a"."b"',
    'a."b"', '"a b"', '"a\\ b"', "\"a\tb\"", "\"\ta\"", "\"a\t\"", "\"a\0b\"", "\"\\\0\"",
    'a(b)c', '(x)a', 'a(x)', 'a(x).b', 'a.(x)b', '(x)', 'a b', ' a', 'a ', 'a .b', 'a. b', 'a (x) b',
    "a\u{0301}", '"😀"', "a\u{00a0}b", "\0a", "a\0b", '!#$%&\'*+-/=?^_`{|}~',
];
$domains = [
    'x.y', 'x.a1', 'x.1a', 'x.1', 'x.123', 'xn--abc.example', 'example.xn--p1ai', 'xn--.com',
    'foo--bar.com', 'a.b', 'a..b', 'a-.b', '(x)example.com', 'exa(x)mple.com', 'example.(x)com', 'example.com(x)',
    '[abc]', '[]', '[ ]', '[\\x]', '[::1]', '[IPv6:::1]', '[IPv6:127.0.0.1]', '[127.0.0.01]',
    '😀.com', 'é.com', "\u{0301}.com", '[a@b]', '[a(b]',
];
foreach (array_merge(array_map(fn ($local) => $local.'@example.com', $locals), array_map(fn ($domain) => 'a@'.$domain, $domains)) as $value) {
    foreach (['email', 'email:strict', 'email:filter', 'email:filter_unicode'] as $rule) {
        new RecordingValidator($translator, ['x' => $value], ['x' => $rule]);
        $cases->captureCurrent();
    }
}
if (file_put_contents($argv[2], json_encode(['cases' => $cases->rows], JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n") === false) {
    throw new RuntimeException("Could not write $argv[2].");
}
