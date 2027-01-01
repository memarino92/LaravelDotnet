<?php
require_once __DIR__.'/native-test-inventory.php';
$source=<<<'PHP'
<?php
class OtherTest { public function testOther() {} }
class TargetTest {
    // public function testComment() {}
    public function testFirst() {
        $fixture='public function testQuoted() {}';
        $nested=new class { public function testNested() {} };
    }
    public static function testSecond() {}
    protected function testProtected() {}
    private static function testPrivate() {}
}
PHP;
if (\LaravelDotnetReference\NativeTestInventory::fromSource($source,'TargetTest')!==['testFirst','testSecond'])
    throw new RuntimeException('Native test inventory included a string, comment, helper class or non-public method.');
