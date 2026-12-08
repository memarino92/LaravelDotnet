<?php

namespace PHPUnit\Framework {
    // Loading the upstream data provider only needs its parent class to exist.
    abstract class TestCase {}
}

namespace {
    use Illuminate\Routing\RouteUri;
    use Illuminate\Tests\Routing\RouteUriTest;

    require $argv[1].'/RouteUri.php';
    require $argv[1].'/RouteUriTest.php';

    $rows = [];
    foreach (RouteUriTest::uriProvider() as [$input, $template, $fields]) {
        $parsed = RouteUri::parse($input);
        if ($parsed->uri !== $template || $parsed->bindingFields !== $fields) {
            throw new RuntimeException("Pinned Laravel disagrees with its fixture for $input");
        }
        $rows[] = ['input' => $input, 'template' => $template, 'fields' => (object) $fields];
    }
    if ($rows === []) {
        throw new RuntimeException('Upstream returned no route URI cases.');
    }
    $json = json_encode($rows, JSON_PRETTY_PRINT | JSON_UNESCAPED_SLASHES | JSON_THROW_ON_ERROR);
    if (file_put_contents($argv[2], $json."\n") === false) {
        throw new RuntimeException("Could not write $argv[2]");
    }
}
