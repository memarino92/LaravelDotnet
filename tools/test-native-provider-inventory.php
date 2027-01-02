<?php
namespace LaravelDotnetReference;

require_once __DIR__.'/native-test-inventory.php';
final class ProviderInventoryProbe extends \PHPUnit\Framework\TestCase {
    public function testPlain(): void {}
    #[\PHPUnit\Framework\Attributes\DataProvider('named')]
    public function testNamed(int $value): void {}
    #[\PHPUnit\Framework\Attributes\DataProvider('numbered')]
    public function testNumbered(int $value): void {}
    public static function named(): array { return ['alpha'=>[1],'quote"name'=>[2]]; }
    public static function numbered(): array { return [[1],[2]]; }
}
$expected=['testNamed with data set "alpha"','testNamed with data set "quote"name"','testNumbered with data set #0','testNumbered with data set #1','testPlain'];
if (NativeTestInventory::caseNames(ProviderInventoryProbe::class,['testPlain','testNamed','testNumbered'])!==$expected)
    throw new \RuntimeException('Native provider inventory omitted or renamed named/numbered/plain cases.');
