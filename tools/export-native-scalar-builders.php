<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
\Illuminate\Support\Carbon::setTestNow(new \Illuminate\Support\Carbon('2024-01-15 12:00:00','UTC'));
foreach([\Illuminate\Validation\Rules\Numeric::class=>'Numeric.php',\Illuminate\Validation\Rules\StringRule::class=>'StringRule.php',\Illuminate\Validation\Rules\Date::class=>'Date.php',\Illuminate\Validation\ValidationRuleParser::class=>'ValidationRuleParser.php'] as $class=>$file){
    if(hash_file('sha256',(new \ReflectionClass($class))->getFileName())!==hash_file('sha256',$argv[1].'/'.$file))throw new \RuntimeException('Installed scalar builder differs from pinned '.$file);
}

// Observe the actual fluent calls while leaving construction and validation to Laravel.
class ScalarBuilder
{
    public array $calls=[];
    public object $rule;
    public function __construct(public string $kind,public array $arguments=[]){
        $class=match($kind){'numeric'=>\Illuminate\Validation\Rules\Numeric::class,'string'=>\Illuminate\Validation\Rules\StringRule::class,'date'=>\Illuminate\Validation\Rules\Date::class};
        $this->rule=new $class(...$arguments);
    }
    public function __call($method,$arguments){
        if($method==='when'||$method==='unless'){
            $condition=(bool)$arguments[0];if($method==='unless')$condition=!$condition;
            if($condition)$arguments[1]($this);elseif(isset($arguments[2]))$arguments[2]($this);
        }else{$this->calls[]=[$method,scalarValue(array_values($arguments))];$this->rule->$method(...$arguments);}
        return $this;
    }
    public function __toString(){return (string)$this->rule;}
}
class ScalarNumeric extends ScalarBuilder {public function __construct(bool $strict=false){parent::__construct('numeric',[$strict]);}}
class ScalarString extends ScalarBuilder {public function __construct(){parent::__construct('string');}}
class ScalarDate extends ScalarBuilder {public function __construct(?string $format=null){parent::__construct('date',[$format]);}}
class ScalarRule
{
    public static function numeric(bool $strict=false){return new ScalarNumeric($strict);}
    public static function string(){return new ScalarString;}
    public static function date(?string $format=null){return new ScalarDate($format);}
}
function scalarValue($value){
    if($value instanceof ScalarBuilder)return ['$builder'=>$value->kind,'arguments'=>$value->arguments,'calls'=>$value->calls];
    if($value instanceof \DateTimeInterface)return ['$date'=>$value->format('Y-m-d\TH:i:s.uP')];
    if($value instanceof \Symfony\Component\HttpFoundation\File\UploadedFile)return ['$file'=>true,'name'=>$value->getClientOriginalName(),'length'=>$value->getSize()];
    if(is_float($value))return is_finite($value)?['$float'=>$value]:['$nonFinite'=>is_nan($value)?'NAN':($value>0?'INF':'-INF')];
    return is_array($value)?array_map('LaravelDotnetReference\\scalarValue',$value):$value;
}
function unwrapScalar($value){return $value instanceof ScalarBuilder?$value->rule:(is_array($value)?array_map('LaravelDotnetReference\\unwrapScalar',$value):$value);}
class ScalarValidator extends RecordingValidator
{
    public array $descriptors;
    public function __construct($translator,array $data,array $rules,array $messages=[],array $attributes=[]){
        $this->descriptors=scalarValue($rules);
        parent::__construct($translator,$data,unwrapScalar($rules),$messages,$attributes);
    }
}
class ScalarCases
{
    public string $method='';public array $rows=[],$strings=[];
    public function stringCase($rule){$text=(string)$rule;$this->strings[]=['source'=>$this->method,'rule'=>scalarValue($rule),'expected'=>$text];return $text;}
    public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Pinned scalar assertion failed '.$this->method);if(str_starts_with($actual,'validation.'))$this->capture();}
    public function assertEmpty($actual){if(!empty($actual))throw new \RuntimeException('Pinned scalar empty assertion failed '.$this->method);$this->capture();}
    public function assertNotEmpty($actual){if(empty($actual))throw new \RuntimeException('Pinned scalar nonempty assertion failed '.$this->method);$this->capture();}
    private function capture(){
        $v=RecordingValidator::$last;$v->passes();
        $this->rows[]=['source'=>$this->method,'input'=>scalarValue($v->originalData),'rules'=>$v->descriptors,'valid'=>$v->messages()->isEmpty(),'messages'=>$v->messages()->all(),'errorMap'=>$v->messages()->toArray()];
    }
    public function run(array $input,array $rules){$v=new ScalarValidator(new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en'),$input,$rules);$this->capture();}
}
$rows=[];$strings=[];
foreach(['ValidationNumericRuleTest.php','ValidationStringRuleTest.php','ValidationDateRuleTest.php'] as $file){
    $source=file_get_contents($argv[1].'/'.$file);$class=pathinfo($file,PATHINFO_FILENAME);
    preg_match_all('/    public function (\w+)\(\)\s*\{.*?(?=\n    (?:public function|\/\*\*)|\n\})/s',$source,$matches);
    preg_match_all('/    public function (\w+)\(/',$source,$allMethods);
    if($matches[1]!==$allMethods[1])throw new \RuntimeException('An upstream scalar test was not replayed: '.$file);
    $declarations=str_replace('(string) $rule','$this->stringCase($rule)',implode("\n",$matches[0]));
    eval('namespace LaravelDotnetReference; use LaravelDotnetReference\ScalarValidator as Validator; use LaravelDotnetReference\ScalarRule as Rule; use LaravelDotnetReference\ScalarNumeric as Numeric; use LaravelDotnetReference\ScalarString as StringRule; use LaravelDotnetReference\ScalarDate as Date; use Illuminate\Support\Carbon; use Illuminate\Translation\ArrayLoader; use Illuminate\Translation\Translator; class '.$class.' extends ScalarCases {'.$declarations.'}');
    $name=__NAMESPACE__.'\\'.$class;$cases=new $name;
    foreach($matches[1] as $method){$cases->method=$class.'::'.$method;$cases->$method();}
    $rows=[...$rows,...$cases->rows];$strings=[...$strings,...$cases->strings];
}
$originalCount=count($rows);$originalStrings=count($strings);$cases=new ScalarCases;$cases->rows=$rows;$cases->strings=$strings;
// Additional chains exercise parser boundaries, metadata and native field-reference comparisons.
$additional=[
    (new ScalarNumeric)->max(10)->min(2),
    (new ScalarNumeric)->integer(true)->between(2,10),
    (new ScalarNumeric)->between(1e-14,1e14),
    (new ScalarNumeric)->min(1.2345678901234567)->max(1.2345678901234567),
    (new ScalarNumeric)->min(-0.0)->max(1e-5)->multipleOf(1e-7),
    (new ScalarString)->startsWith('foo|nullable')->min(3),
    (new ScalarString)->startsWith('foo,bar','a"b')->endsWith('z'),
    (new ScalarDate)->format('d/m/Y')->after('other')->beforeOrEqual('limit'),
    (new ScalarDate)->format('Y/m/d')->after(new \DateTimeImmutable('2024-01-01'))->format('d/m/Y'),
];
$cases->method='scalarBuilderAdditionalChains';foreach($additional as $rule)$cases->stringCase($rule);
$path=$argv[1].'/scalar-builder-upload.txt';file_put_contents($path,'abc');$upload=new \Symfony\Component\HttpFoundation\File\UploadedFile($path,'photo.txt',null,UPLOAD_ERR_OK,true);
$states=[[],[null],[''],[' '],['hello'],['HELLO'],['foo'],['foobar.com'],['a-b_1'],['é'],['10'],['2.50'],['01'],[0],[2],[10],[2.5],[false],[true],[[]],[['hello']],[$upload]];
$dateStates=[[],[null],[''],['not a date'],['2024-01-01'],['2024-01-15'],['2024-02-01'],['2025-01-01'],['01/01/2024'],['15/01/2024'],['2024/01/15'],[new \DateTimeImmutable('2024-01-15')],[0],[false],[[]],[$upload]];
$seen=[];
foreach($cases->strings as $observation){
    $descriptor=$observation['rule'];$key=json_encode($descriptor);if(isset($seen[$key]))continue;$seen[$key]=true;
    // Keep the exact native rule that produced each observed declaration.
    $rule=new ScalarBuilder($descriptor['$builder'],$descriptor['arguments']);
    foreach($descriptor['calls'] as [$method,$arguments]){
        $decode=function($value)use(&$decode){if(is_array($value)&&isset($value['$date']))return new \DateTimeImmutable($value['$date']);if(is_array($value)&&isset($value['$float']))return (float)$value['$float'];return is_array($value)?array_map($decode,$value):$value;};
        $rule->$method(...$decode($arguments));
    }
    $cases->method='scalarBuilderNativeValues:'.$observation['source'];
    foreach($rule->kind==='date'?$dateStates:$states as $state){
        $input=['some_field'=>'10','other'=>'01/01/2024','limit'=>'01/02/2024'];if(count($state))$input['value']=$state[0];
        $cases->run($input,['value'=>[$rule]]);
    }
    foreach(['nullable','sometimes','bail'] as $guard)foreach([[],[null],['bad'],['10']] as $state){$input=[];if(count($state))$input['value']=$state[0];$cases->run($input,['value'=>[$guard,$rule]]);}
    $cases->run(['rows'=>[['value'=>'10'],['value'=>null],[]]],['rows.*.value'=>[$rule]]);
}
file_put_contents($argv[2],json_encode(['now'=>'2024-01-15T12:00:00+00:00','originalCount'=>$originalCount,'originalStrings'=>$originalStrings,'strings'=>$cases->strings,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
