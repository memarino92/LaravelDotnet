<?php

namespace LaravelDotnetReference;

use DateTime;
use DateTimeImmutable;
use DateTimeInterface;
use Illuminate\Support\Carbon;
use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeDateComparisonCases extends FilePresenceCases
{
    protected function convert($value) {
        if ($value instanceof DateTimeInterface) return ['$date'=>$value->format('Y-m-d\TH:i:s.uP')];
        if ($value instanceof Stringable) return ['$stringable'=>(string)$value];
        if ($value instanceof \stdClass) return ['$object'=>true];
        return parent::convert($value);
    }
}
$methods=['testDateEquals','testDateEqualsRespectsCarbonTestNowWhenParameterIsRelative','testBeforeAndAfter','testBeforeAndAfterWithFormat','testBeforeAndAfterDoNotThrowOnNonDateValues','testWeakBeforeAndAfter'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$body='';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.preg_quote($method,'/').'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $methodSource=preg_replace('/(?<![\w>])date\(/','Carbon::now()->format(',$match[0]);
    $methodSource=preg_replace('/new (DateTime(?:Immutable)?)(?=\s*[,;\]])/',"new $1('2018-01-01 00:00:00', new \\DateTimeZone('UTC'))",$methodSource);
    $body.=$methodSource."\n";
}
eval('namespace LaravelDotnetReference; use DateTime; use DateTimeImmutable; use Illuminate\Support\Carbon; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeDateComparisons extends NativeDateComparisonCases {'.$body.'}');
$cases=new ReplayNativeDateComparisons;$cases->includeErrorKeys=true;$cases->messageRules=['date_equals','before','before_or_equal','after','after_or_equal','date_format','date','string','required'];
try {
    foreach ($methods as $method) {Carbon::setTestNow(new Carbon('2018-01-01 00:00:00','UTC'));$cases->method=$method;$cases->$method();}
    $originalCount=count($cases->rows);Carbon::setTestNow(new Carbon('2018-01-01 00:00:00','UTC'));
    $path=$argv[1].'/date-comparison-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'2000-01-01',null,UPLOAD_ERR_OK,true);
    $names=['date_equals','before','before_or_equal','after','after_or_equal'];
    $cases->method='nativeDateComparisonTypes';
    foreach ([null,false,true,0,1,1.25,[],['2000-01-01'],new \stdClass,$file,new Stringable('2000-01-01'),new DateTime('2000-01-01 01:00:00+01:00'),'2000-01-01','invalid'] as $value)
        foreach ($names as $name) $cases->matrix(['upload'=>$value,'other'=>'2000-01-01'],$name.':other');
    $cases->method='nativeDateComparisonReferences';
    foreach ([null,false,0,1.25,[],$file,new Stringable('2000-01-01'),new DateTime('2000-01-01'),'2000-01-01','invalid'] as $other)
        foreach ($names as $name) foreach (['','date_format:Y-m-d|'] as $prefix) $cases->matrix(['upload'=>'2000-01-01','other'=>$other],$prefix.$name.':other');
    $cases->method='nativeDateComparisonGuards';
    foreach ([[],[null],[''],[' '],['invalid'],['2000-01-01']] as $state) foreach ($names as $name) foreach (['','nullable|','sometimes|','bail|'] as $prefix) {
        $input=[];if(count($state))$input['upload']=$state[0];$cases->matrix($input,$prefix.$name.':missing');
    }
    $cases->method='nativeDateComparisonEmptyParameters';
    // Laravel's raw null DateEquals parameter triggers PHP's known strtotime deprecation while formatting errors.
    set_error_handler(static function ($severity,$message) { return $severity===E_DEPRECATED && str_starts_with($message,'strtotime(): Passing null'); });
    try { foreach (['invalid','2000-01-01',null] as $value) foreach ($names as $name) foreach ([':',':""'] as $parameter) $cases->matrix(['upload'=>$value],$name.$parameter); }
    finally { restore_error_handler(); }
    $cases->method='nativeDateComparisonMissingParameters';foreach ($names as $name) $cases->exceptionMatrix(['upload'=>'2000-01-01'],$name,\InvalidArgumentException::class);
    $cases->method='nativeDateComparisonWildcardFormats';
    $cases->scenario(['rows'=>[['start'=>'05/08/2020','end'=>'2020-08-06'],['start'=>'07/08/2020','end'=>'2020-08-06']]],['rows.*.start'=>'date_format:d/m/Y|before:rows.*.end','rows.*.end'=>'date_format:Y-m-d'],['rows.*.start'=>'Start :position','rows.*.end'=>'End :position'],['before'=>':attribute before :date (:other).']);
    $cases->method='nativeDateComparisonLiteralMessages';
    foreach ($names as $name) $cases->scenario(['upload'=>'2000-01-01'],['upload'=>$name.':2018-01-01'],[],[$name=>':attribute against :date (:other).'],['upload'=>['2018-01-01'=>'New year']]);
    foreach (['1970-01-01','@0','today','invalid'] as $reference)
        $cases->scenario(['upload'=>'invalid'],['upload'=>'before:'.$reference.'|after:'.$reference],[$reference=>'Reference label'],['before'=>':date (:other)','after'=>':date (:other)'],['upload'=>[$reference=>'Value alias']]);
    $cases->method='nativeDateEqualsReferences';
    foreach (['date_equals','before','after'] as $name) foreach (['','date_format:Y-m-d|'] as $prefix) {
        $cases->scenario(['rows'=>[['start'=>'2000-01-01','end'=>'2000-01-01']]],['rows.*.start'=>$prefix.$name.':rows.*.end'],[],[]);
        $cases->scenario(['start'=>'2000-01-01','end.date'=>'2000-01-01'],['start'=>$prefix.$name.':end\\.date'],[],[]);
    }
    foreach ($cases->rows as &$row) $row['now']='2018-01-01T00:00:00+00:00';unset($row);
} finally {Carbon::setTestNow();}
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
