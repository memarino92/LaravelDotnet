<?php

namespace LaravelDotnetReference;

use DateTime;
use DateTimeImmutable;
use DateTimeInterface;
use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeDateCases extends FilePresenceCases
{
    protected function convert($value) {
        if ($value instanceof DateTimeInterface) return ['$date'=>$value->format('Y-m-d\TH:i:s.uP')];
        if ($value instanceof Stringable) return ['$stringable'=>(string)$value];
        if (is_float($value) && !is_finite($value)) return ['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
        if ($value instanceof \stdClass) return ['$object'=>true];
        return parent::convert($value);
    }
}
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$method='testValidateDateAndFormat';
if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
$body=preg_replace('/new (DateTime(?:Immutable)?)(?=\s*[,;\]])/',"new $1('2018-01-01 00:00:00', new \\DateTimeZone('UTC'))",$match[0]);
eval('namespace LaravelDotnetReference; use DateTime; use DateTimeImmutable; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeDates extends NativeDateCases {'.$body.'}');
$cases=new ReplayNativeDates;$cases->includeErrorKeys=true;$cases->messageRules=['date','date_format','string','required'];$cases->method=$method;$cases->$method();$originalCount=count($cases->rows);
$path=$argv[1].'/date-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'2024-02-29',null,UPLOAD_ERR_OK,true);
$cases->method='nativeDateTypesAndGuards';
$states=[[],[null],[''],[' '],[false],[true],[0],[123],[20240229],[20240229.0],[1.25],[NAN],[INF],[-INF],[[]],[['2024-02-29']],[new \stdClass],[$file],[new Stringable('2024-02-29')],[new DateTime('2024-02-29 12:30:00+09:00')],[new DateTimeImmutable('2024-02-29')],['2024-02-29'],['2023-02-29'],['today'],['17:43:59']];
foreach ($states as $state) foreach (['date','date_format:Y-m-d','date_format:Ymd','nullable|date','sometimes|date','bail|date|string','date_format:Y-m-d,H:i:s','date_format:U'] as $rule) {
    $input=[];if(count($state))$input['upload']=$state[0];$cases->matrix($input,$rule);
}
$cases->method='nativeCalendarDateEdges';
foreach (['2024-02-30','2024-00-01','2024-01-00','2024-01-01 24:30:00','2024-01-01 25:00:00','2024-01-01 00:00:60','2024-01-01 00:00:61','2024-01-01+00:60','February 29, 2024','February 30, 2024','29 February 2024','01/02/2024','01-02-2024','1.2.2024','2024-02','2024',"2024-02-29\0",'@0','@+1','@-1','@0.5','@.5','@0.0000001','@-62135596800','@-62135596800.000001','@971890963199.999999','@971890963200','@9223372036854775807','@9223372036854775808','@-9223372036854775808','@-9223372036854775809','@9223372036854775807.999999','@-9223372036854775808.000001','@0001','@1.','@1e0',"\0\0 2024-02-29","2024-\0 02-29","2024-02-29\0 12:30:00","2024-02-29\0junk"] as $value) $cases->matrix(['upload'=>$value],'date');
$cases->method='nativeDateFormatEdges';
foreach ([['2024-02-29','Y-m-d'],['2024-02-30','Y-m-d'],['1704157445','U'],[1704157445,'U'],['01','U'],['9223372036854775807','U'],['-9223372036854775808','U'],['9223372036854775808','U'],['-9223372036854775809','U'],['+1','U'],['1704157445.123456','U.u'],['2024-59','Y-z'],['2024-366','Y-z'],['2024-01-01st','Y-m-dS'],['2024-01-01nd','Y-m-dS'],['+2024-01-01','X-m-d'],['2024-01-01','x-m-d'],['2024-01-01 +00:30','Y-m-d p'],['2024,02,29','Y,m,d'],['2024-02-29','Y-m-d,d/m/Y']] as [$value,$format])
    $cases->matrix(['upload'=>$value],'date_format:'.(str_contains($format,',') && $format==='Y,m,d'?'"'.$format.'"':$format));
$cases->method='nativeDateWildcardMessages';
$cases->scenario(['rows'=>[['date'=>'2024-02-29'],['date'=>'bad'],['date'=>$file],['date'=>new DateTime('2024-02-29')]]],['rows.*.date'=>'date|date_format:Y-m-d,H:i:s'],['rows.*.date'=>'Date :position'],['date'=>':attribute is invalid.','date_format'=>':attribute needs :format.']);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
