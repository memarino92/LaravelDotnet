<?php
declare(strict_types=1);

namespace PHPUnit\Framework { abstract class TestCase {} }
namespace {
    use Illuminate\Tests\Support\SupportStrTest;
    require $argv[1].'/SupportStrTest.php';
    $rows = [];
    foreach (['start' => SupportStrTest::dataProviderChopStart(), 'end' => SupportStrTest::dataProviderChopEnd()] as $side => $cases) {
        foreach ($cases as [$subject, $needles, $expected]) {
            $rows[] = [$side, $subject, (array)$needles, $expected];
        }
    }
    file_put_contents($argv[2], json_encode($rows, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR)."\n");
}
