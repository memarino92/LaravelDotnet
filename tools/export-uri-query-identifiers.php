<?php
namespace LaravelDotnetReference;
$uriIdentifierReplay=true;
require __DIR__.'/export-uri-query-interactions.php';
$warnings=[];
set_error_handler(function ($level,$message) use (&$warnings) {
    if ($level !== E_DEPRECATED || !str_starts_with($message,'Implicit conversion from float-string ') || !str_ends_with($message,' to int loses precision')) throw new \ErrorException($message,0,$level);
    $warnings[]=$message; return true;
});
$methods=['test_uuid_method','test_ulid_method','test_enum_method','test_enums_method','test_when_enum_method'];
$cases=[];
foreach ($methods as $method) {
    $events=[]; (new \Illuminate\Tests\Support\SupportUriTest)->$method(); $cases[]=['source'=>$method,'events'=>$events];
}
$values=['',' ','0','1','-1','1.5','1e0','01','A','B','a','invalid','a0a2a2d2-0b87-4a18-83f2-2529882be2de','{a0a2a2d2-0b87-4a18-83f2-2529882be2de}','urn:uuid:a0a2a2d2-0b87-4a18-83f2-2529882be2de','a0a2a2d20b874a1883f22529882be2de','00000000-0000-0000-0000-000000000000','ffffffff-ffff-ffff-ffff-ffffffffffff','01ARZ3NDEKTSV4RRFFQ69G5FAV','01arz3ndektsv4rrffq69g5fav','7ZZZZZZZZZZZZZZZZZZZZZZZZZ','8ZZZZZZZZZZZZZZZZZZZZZZZZZ',"\xff"];
foreach ($values as $value) foreach (['uuid','ulid','enum','enums'] as $method) {
    $arguments=$method==='enum' || $method==='enums' ? ['nested.value',\Illuminate\Tests\Support\Fixtures\TestStringBackedEnum::class] : ['nested.value'];
    $events=[]; $query=(new ObservedUri('https://example.com/?nested[value]='.rawurlencode($value)))->query();
    try { $query->$method(...$arguments); } catch (\Throwable) {}
    $cases[]=['source'=>'identifier-values','events'=>$events];
}
foreach (['A','B','0','-1','1','1.5','1e0','01','invalid',"\xff",'1.999999999999999999999999','0.99999999999999999999999','1e-3','9223372036854775807','9223372036854775808','9223372036854775807.0','-9223372036854775808','-9223372036854775808.5','1e100',' -1 ',"\x851",'1foo','0x1'] as $value) {
    $events=[]; $query=(new ObservedUri('https://example.com/?value='.rawurlencode($value).'&values[one]='.rawurlencode($value).'&values[two]=0'))->query();
    try { $query->enum('value',\Illuminate\Tests\Support\Fixtures\TestIntegerBackedEnum::class); } catch (\Throwable) {}
    try { $query->enums('values',\Illuminate\Tests\Support\Fixtures\TestIntegerBackedEnum::class); } catch (\Throwable) {}
    $cases[]=['source'=>'integer-enums','events'=>$events];
}
foreach (range(0,255) as $byte) {
    $events=[]; $query=(new ObservedUri('https://example.com/?value='.rawurlencode(chr($byte))))->query();
    foreach ([\Illuminate\Tests\Support\Fixtures\TestIntegerBackedEnum::class,\Illuminate\Tests\Support\Fixtures\TestStringBackedEnum::class] as $type)
        try { $query->enum('value',$type); } catch (\Throwable) {}
    $cases[]=['source'=>'enum-bytes','events'=>$events];
}
restore_error_handler();
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'observedMethods'=>$queryNames,'referenceWarnings'=>$warnings,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
