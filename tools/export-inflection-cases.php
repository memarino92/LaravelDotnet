<?php
declare(strict_types=1);

namespace Doctrine\Tests\Inflector\Rules { abstract class LanguageFunctionalTestCase {} }
namespace {
    require $argv[1].'/EnglishFunctionalTest.php';
    $rows = Doctrine\Tests\Inflector\Rules\English\EnglishFunctionalTest::dataSampleWords();
    if (!$rows) throw new RuntimeException('Empty English inflection provider.');
    file_put_contents($argv[2], json_encode($rows, JSON_PRETTY_PRINT | JSON_THROW_ON_ERROR)."\n");
}
