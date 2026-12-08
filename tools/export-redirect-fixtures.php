<?php
declare(strict_types=1);

namespace Orchestra\Testbench { abstract class TestCase {} }
namespace {
    require $argv[1].'/RouteRedirectTest.php';
    $rows = Illuminate\Tests\Integration\Routing\RouteRedirectTest::routeRedirectDataSets();
    if (!$rows) throw new RuntimeException('No Laravel redirect cases found.');
    file_put_contents($argv[2], json_encode($rows, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR)."\n");
}
