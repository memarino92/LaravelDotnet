<?php
declare(strict_types=1);

namespace PHPUnit\Framework { abstract class TestCase {} }
namespace Illuminate\Tests\Support\Concerns { trait TestsInteractsWithDataContract {} }
namespace {
    require $argv[1].'/HttpRequestTest.php';
    $rows = Illuminate\Tests\Http\HttpRequestTest::getPrefersCases();
    if (!$rows) throw new RuntimeException('No content negotiation rows found.');
    file_put_contents($argv[2], json_encode($rows, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
}
