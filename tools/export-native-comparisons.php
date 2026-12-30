<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
require __DIR__.'/reference-validation/metadata-file-mocks.php';

class NativeComparisonCases extends FilePresenceCases
{
    public function getMockBuilder(string $class): MetadataMockBuilder { return new MetadataMockBuilder($class); }
    public function assertEquals($expected,$actual): void
    {
        if ($expected != $actual) throw new \RuntimeException('Pinned numeric message failed in '.$this->method);
        $this->messages[]=['source'=>$this->method,'message'=>$actual];
    }
    protected function convert($value) {
        if ($value instanceof MetadataFile || $value instanceof MetadataUpload)
            return ['$file'=>true,'name'=>'reference.txt','length'=>$value->getSize()];
        return parent::convert($value);
    }
}
$methods=['testGreaterThan','testLessThan','testGreaterThanOrEqual','testLessThanOrEqual',
    'testValidateGtPlaceHolderIsReplacedProperly','testValidateLtPlaceHolderIsReplacedProperly',
    'testValidateGtePlaceHolderIsReplacedProperly','testValidateLtePlaceHolderIsReplacedProperly',
    'testValidateGtMessagesAreCorrect','testValidateGteMessagesAreCorrect','testValidateLtMessagesAreCorrect','testValidateLteMessagesAreCorrect'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php'); $body='';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.$method.'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use Symfony\Component\HttpFoundation\File\File; use Symfony\Component\HttpFoundation\File\UploadedFile; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeComparisons extends NativeComparisonCases {'.$body.'}');
$cases=new ReplayNativeComparisons; $cases->includeErrorKeys=true;
$cases->messageRules=array_merge($cases->messageRules,['numeric','array']);
foreach (['gt','gte','lt','lte'] as $name) {
    $cases->messageRules[]=$name;
    foreach (['numeric','string','array','file'] as $type) $cases->messageRules[]=$name.'.'.$type;
}
foreach ($methods as $method) { $cases->method=$method; $cases->$method(); }
$originalCount=count($cases->rows);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows,'originalMessageAssertions'=>$cases->messages,
    'adaptations'=>['Pinned PHPUnit file mocks use Symfony subclasses overriding only their configured metadata methods; C# uses IFormFile metadata without opening streams. Temporary paths and client names normalize to reference.txt.']],
    JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
