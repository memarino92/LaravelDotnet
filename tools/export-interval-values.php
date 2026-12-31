<?php
namespace LaravelDotnetReference;
$uriIntervalReplay=true; $uriIdentifierReplay=true;
require __DIR__.'/export-uri-query-interactions.php';
if (\Composer\InstalledVersions::getReference('nesbot/carbon') !== $manifest['dependencies']['carbon']['commit']) throw new \RuntimeException('Installed Carbon interval package differs from pin.');
foreach ([\Carbon\CarbonInterval::class=>'src/Carbon/CarbonInterval.php',\Carbon\Unit::class=>'src/Carbon/Unit.php'] as $class=>$file)
    if (hash_file('sha256',(new \ReflectionClass($class))->getFileName()) !== $manifest['dependencies']['carbon']['files'][$file]) throw new \RuntimeException('Installed interval source differs from pin.');
$events=[]; (new \Illuminate\Tests\Support\SupportUriTest)->test_interval_method();
$cases=[['source'=>'test_interval_method','events'=>$events]];
$values=['PT','P','P1W-1D','PT-0.5S','P1.5D','P0.5W','-1 week 2 days','1 week -2 days','9007199254740993 seconds','PT9007199254740993S','','0','90','P1Y2M3DT4H5M6S','PT0S','P0D','P2W','P1M','PT1M','P1DT25H','PT0.5S','-P1D','2 hours 30 minutes','1.5 hours','-1.5 hours','1.5 months','0.5 years','1.25 days','1 millisecond','0.000001 seconds','1 microsecond','2 weeks 3 days','1 century','1 millennium','next monday','tomorrow','1 day ago','invalid',"\xff"];
foreach ($values as $value) foreach ([null,'second','minute','hour','day','week','month','quarter','year','millisecond','microsecond'] as $unit) {
    $events=[]; $query=(new ObservedUri('https://example.com/?value='.rawurlencode($value)))->query();
    try { $query->interval('value',$unit); } catch (\Throwable) {}
    $cases[]=['source'=>'interval-values','events'=>$events];
}
foreach ([null,'seconds','Hours','bogus',\Carbon\Unit::Minute,\Carbon\Unit::Millisecond,\Carbon\Unit::Year] as $unit) {
    $events=[]; $query=(new ObservedUri('https://example.com/?value=1.5'))->query();
    try { $query->interval('value',$unit); } catch (\Throwable) {}
    $cases[]=['source'=>'interval-units','events'=>$events];
}
foreach (range(0,255) as $byte) {
    $events=[]; $query=(new ObservedUri('https://example.com/?value='.rawurlencode('1'.chr($byte).'hour')))->query();
    try { $query->interval('value'); } catch (\Throwable) {}
    $cases[]=['source'=>'interval-bytes','events'=>$events];
}
foreach (\Carbon\Unit::cases() as $unit) foreach (['0','1','-1','1.5','-1.5','0.000001','0.0000004','0.9999996','-0.9999996','59.9999999','1e3','1e20'] as $number) {
    $events=[]; $query=(new ObservedUri('https://example.com/?value='.rawurlencode($number)))->query();
    try { $query->interval('value',$unit); } catch (\Throwable) {}
    $cases[]=['source'=>'interval-fractions','events'=>$events];
}
$directCases=[];
foreach ([...$values,'0 seconds','1 h','2 mo','3 yrs','1 ms','1 µs',"1\u{00a0}hour","1\u{202f}hour","1\u{2003}hour",'1,5 seconds','prefix 2 hours','+1.5 hours','1e3 seconds','1 hour and 30 minutes','next week','this month','last day of this month'] as $input) foreach (['make','fromString'] as $method) {
    try { $directCases[]=['method'=>$method,'input'=>base64_encode($input),'result'=>native(\Carbon\CarbonInterval::$method($input))]; }
    catch (\Throwable $error) { $directCases[]=['method'=>$method,'input'=>base64_encode($input),'error'=>get_class($error)]; }
}
file_put_contents($argv[2],json_encode(['directCases'=>$directCases,'originalMethods'=>['test_interval_method'],'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
